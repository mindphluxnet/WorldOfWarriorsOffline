using System;
using UnityEngine;

namespace WarriorsOffline
{
    // Echtes Vollbild auf modernen Geraeten:
    //   - Immersive Sticky: Navigations- und Statusleiste ausblenden
    //   - Display-Cutout (Kameraloch) mitbenutzen statt dort einen schwarzen Balken zu lassen
    // Der Patcher haengt Apply() an SessionAnalytics.Awake() und .OnApplicationPause() an,
    // weil Android die Flags nach einem Fokuswechsel zuruecksetzen kann.
    // Das Seitenverhaeltnis bleibt bewusst bei Androids Standard (1,86:1, Balken links/rechts):
    // Kino-Sequenzen und Ladebildschirm des Spiels sind nicht fuer breitere Displays gebaut.
    public static class FullScreen
    {
        const int SYSTEM_UI_FLAG_LAYOUT_STABLE = 0x100;
        const int SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION = 0x200;
        const int SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN = 0x400;
        const int SYSTEM_UI_FLAG_HIDE_NAVIGATION = 0x2;
        const int SYSTEM_UI_FLAG_FULLSCREEN = 0x4;
        const int SYSTEM_UI_FLAG_IMMERSIVE_STICKY = 0x1000;
        const int LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES = 1;

        public static void Apply(Component caller)
        {
            if (Application.platform != RuntimePlatform.Android) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    if (activity == null) return;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ApplyOnUiThread(activity)));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] Vollbild: " + e.Message);
            }
        }

        static void ApplyOnUiThread(AndroidJavaObject activity)
        {
            try
            {
                int sdk;
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    sdk = version.GetStatic<int>("SDK_INT");

                var window = activity.Call<AndroidJavaObject>("getWindow");
                if (sdk >= 28)
                {
                    var attrs = window.Call<AndroidJavaObject>("getAttributes");
                    if (attrs.Get<int>("layoutInDisplayCutoutMode") != LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES)
                    {
                        attrs.Set("layoutInDisplayCutoutMode", LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES);
                        window.Call("setAttributes", attrs);
                    }
                }
                if (sdk >= 19)
                {
                    var decor = window.Call<AndroidJavaObject>("getDecorView");
                    decor.Call("setSystemUiVisibility",
                        SYSTEM_UI_FLAG_LAYOUT_STABLE | SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN |
                        SYSTEM_UI_FLAG_HIDE_NAVIGATION | SYSTEM_UI_FLAG_FULLSCREEN | SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offline] Vollbild (UI-Thread): " + e.Message);
            }
        }
    }
}
