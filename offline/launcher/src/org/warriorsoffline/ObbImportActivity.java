package org.warriorsoffline;

import android.app.Activity;
import android.content.Intent;
import android.database.Cursor;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;

import java.io.EOFException;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.FilterInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.channels.FileChannel;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import java.util.zip.CRC32;
import java.util.zip.Inflater;
import java.util.zip.InflaterInputStream;

/**
 * Start-Activity der Offline-Version (Technik aus acp-reborn). Liegt die OBB schon am Platz, startet
 * sofort das Spiel. Sonst waehlt der Spieler die OBB- oder die ganze XAPK-Datei aus, und die Spieldaten
 * werden in den OBB-Ordner der App kopiert. Dort darf eine App ohne Berechtigung und ohne adb schreiben.
 */
public class ObbImportActivity extends Activity {
    // muss zu Game.ObbName/ObbSize in installer/src/Patching.cs passen
    private static final String OBB_NAME = "main.145.com.mindcandy.warriors.obb";
    private static final long OBB_SIZE = 1073622826L;
    private static final long OBB_CRC32 = 0x37b24b8eL;
    private static final String GAME_ACTIVITY = "com.mindcandy.androidbridge.UnityPlayerNativeActivity";
    private static final int REQUEST_PICK = 1;
    private static final boolean GERMAN = "de".equals(Locale.getDefault().getLanguage());

    private TextView mText;
    private Button mButton;
    private ProgressBar mBar;
    private boolean mCopying;

    private static String t(String de, String en) {
        return GERMAN ? de : en;
    }

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        File obb = obbFile();
        if (obb != null && obb.length() == OBB_SIZE) {
            startGame();
            return;
        }
        buildUi();
        mText.setText(t("Die Spieldaten fehlen noch.\n\nWähle die Datei " + OBB_NAME + " (ca. 1 GB) aus, z. B. im Ordner "
                        + "„Download“. Die XAPK-Datei des Spiels geht auch. Die Daten werden einmalig ins Spiel übernommen, "
                        + "danach kannst du die Datei löschen.",
                "The game data is missing.\n\nChoose the file " + OBB_NAME + " (about 1 GB), e.g. in the Download folder. "
                        + "The game's XAPK file works too. The data is copied into the game once; "
                        + "you can delete the file afterwards."));
    }

    /** null, wenn der Speicher gerade nicht verfuegbar ist. */
    private File obbFile() {
        File dir = getObbDir();
        return dir == null ? null : new File(dir, OBB_NAME);
    }

    private void startGame() {
        startActivity(new Intent().setClassName(this, GAME_ACTIVITY));
        finish();
        overridePendingTransition(0, 0);
    }

    private void buildUi() {
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setGravity(Gravity.CENTER);
        int pad = dp(24);
        root.setPadding(pad, pad, pad, pad);

        TextView title = new TextView(this);
        title.setText("World of Warriors Offline");
        title.setTextColor(Color.WHITE);
        title.setTextSize(TypedValue.COMPLEX_UNIT_SP, 22);
        title.setGravity(Gravity.CENTER);
        root.addView(title);

        mText = new TextView(this);
        mText.setTextColor(Color.LTGRAY);
        mText.setTextSize(TypedValue.COMPLEX_UNIT_SP, 16);
        mText.setGravity(Gravity.CENTER);
        mText.setPadding(0, dp(16), 0, dp(16));
        root.addView(mText, new LinearLayout.LayoutParams(dp(520), LinearLayout.LayoutParams.WRAP_CONTENT));

        mBar = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        mBar.setMax(1000);
        mBar.setVisibility(View.GONE);
        root.addView(mBar, new LinearLayout.LayoutParams(dp(400), LinearLayout.LayoutParams.WRAP_CONTENT));

        mButton = new Button(this);
        mButton.setText(t("Datei auswählen", "Choose file"));
        mButton.setOnClickListener(v -> pick());
        root.addView(mButton, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT));

        // scrollbar, falls grosse Schrift auf kleinen Displays nicht passt
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Color.BLACK);
        scroll.setFillViewport(true);
        scroll.addView(root);
        setContentView(scroll);
    }

    private int dp(int v) {
        return (int) TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, v, getResources().getDisplayMetrics());
    }

    private void pick() {
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("*/*");
        startActivityForResult(i, REQUEST_PICK);
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        if (requestCode == REQUEST_PICK && resultCode == RESULT_OK && data != null && data.getData() != null && !mCopying)
            copy(data.getData());
    }

    @Override
    public void onBackPressed() {
        if (!mCopying)
            super.onBackPressed();
    }

    private void copy(final Uri uri) {
        mCopying = true;
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        mButton.setVisibility(View.GONE);
        mBar.setVisibility(View.VISIBLE);
        mBar.setProgress(0);
        mText.setText(t("Spieldaten werden übernommen …", "Copying the game data …"));
        new Thread(() -> {
            String error = copyBlocking(uri);
            runOnUiThread(() -> {
                mCopying = false;
                getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                if (error == null) {
                    if (!isFinishing() && !isDestroyed())
                        startGame();
                    return;
                }
                mBar.setVisibility(View.GONE);
                mButton.setVisibility(View.VISIBLE);
                mText.setText(error);
            });
        }).start();
    }

    /** null bei Erfolg, sonst die Fehlermeldung. */
    private String copyBlocking(Uri uri) {
        File obb = obbFile();
        if (obb == null)
            return t("Der Speicher des Handys ist gerade nicht verfügbar.", "The phone's storage is not available right now.");
        File dir = obb.getParentFile();
        dir.mkdirs();
        File part = new File(dir, OBB_NAME + ".part");
        part.delete(); // Rest eines abgebrochenen Versuchs
        if (dir.getUsableSpace() < OBB_SIZE)
            return t("Nicht genug freier Speicher: Es werden " + (OBB_SIZE >> 20) + " MB benötigt.",
                    "Not enough free storage: " + (OBB_SIZE >> 20) + " MB are needed.");
        boolean ok = false;
        try (ParcelFileDescriptor fd = getContentResolver().openFileDescriptor(uri, "r")) {
            if (fd == null)
                throw new IOException(uri.toString());
            FileInputStream in = new FileInputStream(fd.getFileDescriptor());
            if (isObb(uri)) {
                ok = copyObb(in, part);
            } else {
                InputStream entry = openObbInXapk(in);
                ok = entry != null && copyObb(entry, part);
            }
            if (!ok)
                return t("Das ist nicht die richtige oder keine vollständige Datei. Wähle " + OBB_NAME
                                + " oder die XAPK von World of Warriors 1.13.1. Lade die Datei sonst noch einmal herunter.",
                        "This is not the right file, or it is incomplete. Choose " + OBB_NAME
                                + " or the World of Warriors 1.13.1 XAPK. Otherwise download the file again.");
            obb.delete();
            if (!part.renameTo(obb)) {
                ok = false;
                return t("Die Datei konnte nicht abgelegt werden.", "The file could not be stored.");
            }
            return null;
        } catch (IOException | RuntimeException e) {
            ok = false;
            return t("Kopieren fehlgeschlagen: ", "Copying failed: ") + e.getMessage();
        } finally {
            if (!ok)
                part.delete();
        }
    }

    /**
     * Sucht die OBB ueber das Inhaltsverzeichnis am Ende der XAPK; null, wenn sie fehlt. ZipInputStream geht
     * nicht: APKPure speichert die Eintraege unkomprimiert und ohne Groesse im lokalen Header.
     */
    private static InputStream openObbInXapk(FileInputStream in) throws IOException {
        FileChannel ch = in.getChannel();
        long size = ch.size();
        ByteBuffer tail = read(ch, Math.max(0, size - 22 - 65535), (int) Math.min(size, 22 + 65535));
        int end = tail.limit() - 22;
        while (end >= 0 && tail.getInt(end) != 0x06054b50)
            end--;
        if (end < 0)
            return null;
        ByteBuffer dir = read(ch, tail.getInt(end + 16) & 0xffffffffL, tail.getInt(end + 12));
        for (int p = 0; p + 46 <= dir.limit() && dir.getInt(p) == 0x02014b50; ) {
            int nameLength = dir.getShort(p + 28) & 0xffff;
            String name = new String(dir.array(), p + 46, nameLength, StandardCharsets.UTF_8);
            if (name.equals(OBB_NAME) || name.endsWith("/" + OBB_NAME)) {
                int method = dir.getShort(p + 10);
                if ((dir.getInt(p + 24) & 0xffffffffL) != OBB_SIZE || (method != 0 && method != 8))
                    return null;
                long local = dir.getInt(p + 42) & 0xffffffffL;
                ByteBuffer header = read(ch, local, 30);
                ch.position(local + 30 + (header.getShort(26) & 0xffff) + (header.getShort(28) & 0xffff));
                return method == 0 ? new Limited(in, OBB_SIZE) : new InflaterInputStream(in, new Inflater(true), 1 << 16);
            }
            p += 46 + nameLength + (dir.getShort(p + 30) & 0xffff) + (dir.getShort(p + 32) & 0xffff);
        }
        return null;
    }

    private static ByteBuffer read(FileChannel ch, long position, int length) throws IOException {
        if (length < 0 || length > 1 << 24)
            throw new IOException("ZIP");
        ByteBuffer b = ByteBuffer.allocate(length).order(ByteOrder.LITTLE_ENDIAN);
        ch.position(position);
        while (b.hasRemaining())
            if (ch.read(b) < 0)
                throw new EOFException();
        b.flip();
        return b;
    }

    /** Liefert nur die ersten n Bytes: hinter dem Eintrag geht die XAPK weiter. */
    private static final class Limited extends FilterInputStream {
        private long left;

        Limited(InputStream in, long n) {
            super(in);
            left = n;
        }

        @Override
        public int read(byte[] b, int off, int len) throws IOException {
            if (left <= 0)
                return -1;
            int n = super.read(b, off, (int) Math.min(len, left));
            if (n > 0)
                left -= n;
            return n;
        }
    }

    /** Kopiert genau eine OBB und prueft Groesse und Pruefsumme. */
    private boolean copyObb(InputStream in, File target) throws IOException {
        CRC32 crc = new CRC32();
        long done = 0;
        int shown = -1;
        try (OutputStream out = new FileOutputStream(target)) {
            byte[] buf = new byte[1 << 20];
            int n;
            while ((n = in.read(buf)) > 0) {
                done += n;
                if (done > OBB_SIZE)
                    return false;
                out.write(buf, 0, n);
                crc.update(buf, 0, n);
                final int permille = (int) (done * 1000 / OBB_SIZE);
                if (permille != shown) {
                    shown = permille;
                    runOnUiThread(() -> mBar.setProgress(permille));
                }
            }
        }
        return done == OBB_SIZE && crc.getValue() == OBB_CRC32;
    }

    /** OBB oder XAPK? Entscheidend ist die Groesse; kennt der Anbieter sie nicht, der Dateiname. */
    private boolean isObb(Uri uri) {
        String[] columns = {OpenableColumns.SIZE, OpenableColumns.DISPLAY_NAME};
        try (Cursor c = getContentResolver().query(uri, columns, null, null, null)) {
            if (c != null && c.moveToFirst()) {
                if (!c.isNull(0) && c.getLong(0) > 0)
                    return c.getLong(0) == OBB_SIZE;
                String name = c.getString(1);
                return name == null || !name.toLowerCase(Locale.ROOT).endsWith("apk");
            }
        } catch (RuntimeException e) {
            // unbekannt: als OBB behandeln, die Pruefsumme entscheidet
        }
        return true;
    }
}
