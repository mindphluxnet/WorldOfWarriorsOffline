using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace WarriorsOffline
{
    // Ersetzt Google Play Billing: Echtgeld-Pakete kosten Muenzen.
    // Der Patcher leitet folgende IAPManager-Methoden hierher um:
    //   get_HasProducts, get_IsReady, get_RequestingProducts, GetFormatedPrice,
    //   RefreshProductDetails, PurchaseItem
    public static class OfflineIAP
    {
        // Aufschlag gegenueber dem Gold-Kurs des Shops, damit Muenzen -> rote Edelsteine
        // teurer ist als rote Edelsteine -> Muenzen (sonst koennte man endlos tauschen).
        const float GemMarkup = 1.05f;
        // Spielzeit-Kurs fuer Pakete: 1 Euro Originalpreis ~ so viele Kaempfe an Muenzen
        const float BattlesPerEuro = 10f;
        const int FallbackPrice = 5000;

        public static bool HasProducts(IAPManager self)
        {
            return true;
        }

        public static bool IsReady(IAPManager self)
        {
            return true;
        }

        public static bool RequestingProducts(IAPManager self)
        {
            return false;
        }

        public static void RefreshProductDetails(IAPManager self, Action completedCallback)
        {
            if (completedCallback != null) completedCallback();
        }

        public static string GetFormatedPrice(IAPManager self, string productID)
        {
            return FormatCoins(PriceFor(productID)) + " {soft}";
        }

        public static void PurchaseItem(IAPManager self, string productID, Action<IAPManager.PurchaseResult> completedCallback)
        {
            if (completedCallback == null) completedCallback = delegate { };
            int price = PriceFor(productID);
            var popups = SingletonAsset<GenericPopups>.Instance;
            var ui = PrefabSingleton<UIPopup>.Instance;

            if ((int)PlayerStats.Instance.Coins < price)
            {
                ui.ShowOK(popups.GetPopup(GenericPopups.ShopPopups.InsufficientSoftCurrency), delegate { }, s => s);
                return;
            }

            string name = ProductName(productID);
            ui.Show(popups.GetPopup(GenericPopups.ShopPopups.ConfirmSoftCurrencyPurchase), delegate
            {
                PlayerStats.Instance.RemoveCoins(price, "offline_iap", productID);
                RecordPurchase(productID);
                IProduct product = ProductManager.GetProduct(productID);
                if (product != null) product.PurchaseSucessful();
                else SaveGame.Instance.SaveAllGameData(true);
                Debug.Log("[Offline] Paket " + productID + " fuer " + price + " Muenzen gekauft");
                completedCallback(IAPManager.PurchaseResult.SUCCESS);
            }, delegate { }, text => text.Replace("{GOLD_COST}", FormatCoins(price) + " {soft}").Replace("{GOLD_AMOUNT}", name));
        }

        // ------------------------------------------------------------ Angebots-Popups

        // Postfix von OfferPopup<T>.Show(): Die Kaufen-Knoepfe enthalten fest eingebaute
        // Echtgeld-Preise aus dem Prefab ("£3.99"). Die werden durch den Muenzpreis ersetzt.
        public static void FixOfferPrices(Component popup)
        {
            try
            {
                ProductBundle[] bundles = null;
                var offerField = popup.GetType().GetField("_Offer", BindingFlags.Public | BindingFlags.Instance);
                var offer = offerField != null ? offerField.GetValue(popup) as ProductOffer : null;
                if (offer != null) bundles = offer.ProductBundles;

                foreach (var label in popup.GetComponentsInChildren<UILabel>(true))
                {
                    string text = label.text;
                    if (string.IsNullOrEmpty(text) || !MoneyPattern.IsMatch(text)) continue;
                    var bundle = BundleFor(label.transform, popup.transform, bundles);
                    if (bundle == null) continue;
                    label.text = MoneyPattern.Replace(text, FormatCoins(PriceFor(bundle.ProductID)) + " {soft}");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] Angebotspreise nicht ersetzt: " + e.Message);
            }
        }

        static readonly Regex MoneyPattern = new Regex(@"(?:[£$€]\s?\d+(?:[.,]\d{1,2})?)|(?:\d+(?:[.,]\d{1,2})?\s?[£$€])");

        // Bundle des naechsten ProductBundleTemplate ueber dem Label, sonst das einzige Bundle des Angebots
        static ProductBundle BundleFor(Transform t, Transform stop, ProductBundle[] bundles)
        {
            var field = typeof(ProductBundleTemplate).GetField("_productBundle", BindingFlags.NonPublic | BindingFlags.Instance);
            for (; t != null; t = t.parent)
            {
                var template = t.GetComponent<ProductBundleTemplate>();
                if (template != null && field != null)
                {
                    var b = field.GetValue(template) as ProductBundle;
                    if (b != null) return b;
                }
                if (t == stop) break;
            }
            return bundles != null && bundles.Length == 1 ? bundles[0] : null;
        }

        // ------------------------------------------------------------ Preise

        static string FormatCoins(int coins)
        {
            // Tausenderpunkte von Hand: Unitys Mono auf Android hat nicht alle Kulturdaten.
            string s = Math.Abs(coins).ToString();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append('.');
                sb.Append(s[i]);
            }
            return (coins < 0 ? "-" : string.Empty) + sb;
        }

        // Muenzen pro rotem Edelstein laut Gold-Shop (bester Kurs bei aktuellem Kartenfortschritt)
        static float CoinsPerGem
        {
            get
            {
                float best = 0f;
                var gold = ShopList.Instance._Gold;
                if (gold != null)
                {
                    foreach (var item in gold)
                    {
                        if (item == null || item._Amount == null) continue;
                        int gems = item.Price;
                        if (gems <= 0) continue;
                        best = Mathf.Max(best, (float)item._Amount.Value / gems);
                    }
                }
                return best > 0f ? best : 100f;
            }
        }

        static int Round(float coins)
        {
            int step = coins >= 10000 ? 500 : coins >= 1000 ? 100 : 10;
            return Mathf.Max(step, Mathf.CeilToInt(coins / step) * step);
        }

        // Muenzen fuer einen normalen Kampf auf der aktuellen Karte (dieselbe Groesse,
        // nach der auch der Gold-Shop skaliert)
        static float CoinsPerBattle
        {
            get
            {
                try
                {
                    int c = EconomyHelpers.SoftCurrencyAtCurrentMapProgression(1f);
                    if (c > 0) return c;
                }
                catch (Exception) { }
                return 25f;
            }
        }

        // Spielzeit-Preis: VIP-Punkte entsprechen ungefaehr Euro-Cent. Enthaltene Muenzen
        // kommen obendrauf, sonst wuerde man beim Kauf Muenzen verdienen.
        static int PlaytimePrice(int vipPoints, ProductItem[] items)
        {
            float coins = 0f;
            if (items != null)
                foreach (var item in items)
                    if (item != null && item._Type == ProductItem.ItemType.Coins) coins += item._Amount;
            return Round(vipPoints / 100f * BattlesPerEuro * CoinsPerBattle + coins);
        }

        // Was der Inhalt im Gold-Shop wieder an Muenzen einbringen wuerde (rote Edelsteine + Muenzen)
        static float ConvertibleValue(ProductItem[] items)
        {
            float value = 0f;
            if (items == null) return value;
            float perGem = CoinsPerGem;
            foreach (var item in items)
            {
                if (item == null) continue;
                if (item._Type == ProductItem.ItemType.RedGems) value += item._Amount * perGem;
                else if (item._Type == ProductItem.ItemType.Coins) value += item._Amount;
            }
            return value;
        }

        static int GemPackPrice(ShopList.IAPItem item)
        {
            return Round(item._Amount * CoinsPerGem * GemMarkup);
        }

        static int TimesPurchased(string productID)
        {
            int n;
            return State.Data.IapPurchases.TryGetValue(productID, out n) ? n : 0;
        }

        static void RecordPurchase(string productID)
        {
            State.Data.IapPurchases[productID] = TimesPurchased(productID) + 1;
            State.Save();
        }

        public static int PriceFor(string productID)
        {
            try
            {
                // Reine Edelstein-Pakete: immer zum Gold-Shop-Kurs (sonst endloser Tausch)
                foreach (var g in ShopList.Instance._Gems)
                    if (g != null && g.ProductID == productID && g._Amount > 0)
                        return GemPackPrice(g);

                int vip = 0;
                ProductItem[] items = null;
                var bundles = SingletonAsset<ProductBundles>.Instance._ProductBundles;
                if (bundles != null)
                    foreach (var b in bundles)
                        if (b != null && b.ProductID == productID && b.VIPPoints >= vip) { vip = b.VIPPoints; items = b._Items; }
                var shopBundles = SingletonAsset<ShopBundles>.Instance._IAPBundles;
                if (shopBundles != null)
                    foreach (var b in shopBundles)
                        if (b != null && b.ProductID == productID && b.VIPPoints >= vip) { vip = b.VIPPoints; items = b._Items; }

                if (vip > 0)
                {
                    int price = PlaytimePrice(vip, items);
                    // Erster Kauf zum Spielzeit-Preis; danach nie unter dem Tauschwert des
                    // Inhalts, damit sich Paket kaufen -> Edelsteine in Gold tauschen nicht lohnt.
                    if (TimesPurchased(productID) > 0)
                        price = Mathf.Max(price, Round(ConvertibleValue(items) * GemMarkup));
                    return price;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] Preis fuer " + productID + " nicht berechenbar: " + e.Message);
            }
            return FallbackPrice;
        }

        static string ProductName(string productID)
        {
            try
            {
                foreach (var g in ShopList.Instance._Gems)
                    if (g != null && g.ProductID == productID)
                        return g._Amount + " {hard}";
                var bundles = SingletonAsset<ProductBundles>.Instance._ProductBundles;
                if (bundles != null)
                    foreach (var b in bundles)
                        if (b != null && b.ProductID == productID) return b.Name;
                var shopBundles = SingletonAsset<ShopBundles>.Instance._IAPBundles;
                if (shopBundles != null)
                    foreach (var b in shopBundles)
                        if (b != null && b.ProductID == productID) return b.Name;
            }
            catch (Exception) { }
            return productID;
        }
    }
}
