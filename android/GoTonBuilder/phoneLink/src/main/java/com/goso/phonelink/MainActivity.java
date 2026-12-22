package com.goso.phonelink;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.drawable.Drawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.OpenableColumns;
import android.provider.Settings;
import android.text.TextUtils;
import android.view.View;
import android.widget.EditText;
import android.widget.TextView;
import android.widget.Toast;

import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.appcompat.app.AppCompatActivity;
import androidx.core.content.ContextCompat;

import com.google.android.material.button.MaterialButton;
import com.journeyapps.barcodescanner.ScanContract;
import com.journeyapps.barcodescanner.ScanOptions;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;

public class MainActivity extends AppCompatActivity {
    private static final int MAX_FILE = 32 * 1024 * 1024;
    private EditText hostBox, codeBox;
    private TextView statusText, phoneInfoText, logText;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private ScheduledExecutorService poller;
    private volatile boolean polling = false;
    private long lastLogMs = 0;

    private final ActivityResultLauncher<ScanOptions> scanLauncher = registerForActivityResult(new ScanContract(), result -> {
        if (result.getContents() != null) {
            handlePairUri(result.getContents());
        } else {
            log("QR scan cancelled.");
        }
    });

    private final ActivityResultLauncher<Intent> screenLauncher = registerForActivityResult(
            new ActivityResultContracts.StartActivityForResult(), result -> {
                if (result.getResultCode() == Activity.RESULT_OK && result.getData() != null) {
                    startScreenService(result.getResultCode(), result.getData());
                } else {
                    toast("Screen sharing permission was not granted.");
                }
            });

    private final ActivityResultLauncher<String[]> fileLauncher = registerForActivityResult(
            new ActivityResultContracts.OpenDocument(), uri -> {
                if (uri != null) uploadFile(uri);
            });

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        try {
            setContentView(R.layout.activity_phone_link);

            hostBox = findViewById(R.id.hostBox);
            codeBox = findViewById(R.id.codeBox);
            statusText = findViewById(R.id.statusText);
            phoneInfoText = findViewById(R.id.phoneInfoText);
            logText = findViewById(R.id.logText);

            try { hostBox.setText(PhonePrefs.host(this)); } catch (Throwable ignored) {}
            try { updateStatusUi(); } catch (Throwable ignored) {}

            bindClick(R.id.scanBtn, v -> openScanner());
            bindClick(R.id.pairBtn, v -> manualPair());
            bindClick(R.id.shareWallpaperBtn, v -> shareWallpaper());
            bindClick(R.id.pickFileBtn, v -> { try { fileLauncher.launch(new String[]{"*/*"}); } catch (Throwable t) { toast("Could not open file picker: " + t.getMessage()); } });
            bindClick(R.id.screenBtn, v -> requestScreenShare());
            bindClick(R.id.stopScreenBtn, v -> {
                try {
                    Intent i = new Intent(this, ScreenShareService.class);
                    i.setAction(ScreenShareService.ACTION_STOP);
                    startService(i);
                    log("Screen sharing stopped.");
                } catch (Throwable t) { toast("Could not stop screen share: " + t.getMessage()); }
            });
            bindClick(R.id.remoteBtn, v -> openRemoteDesktop());
            bindClick(R.id.unlockBtn, v -> unlockGoOs());
            bindClick(R.id.messengerBtn, v -> openMessenger());
            bindClick(R.id.meetBtn, v -> openUrl("https://meet.google.com/new"));
            bindClick(R.id.notifBtn, v -> {
                try { startActivity(new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)); }
                catch (Throwable t) { toast("Open Settings > Notification access and enable Link To GoOS 1™."); }
            });
            bindClick(R.id.refreshBtn, v -> {
                try { refreshStatusAsync(); sendHeartbeatNow(); log("Status refreshed."); } catch (Throwable t) { log("Refresh failed: " + t.getMessage()); }
            });

            try { handleIntent(getIntent()); } catch (Throwable t) { log("Intent error: " + t.getMessage()); }
        } catch (Throwable t) {
            showStartupError(t);
        }
    }

    private void bindClick(int id, View.OnClickListener l) {
        try {
            View v = findViewById(id);
            if (v != null) v.setOnClickListener(l);
        } catch (Throwable ignored) {}
    }

    private void showStartupError(Throwable t) {
        try {
            android.util.Log.e("GoOSPhoneLink", "onCreate failed", t);
            android.widget.LinearLayout l = new android.widget.LinearLayout(this);
            l.setOrientation(android.widget.LinearLayout.VERTICAL);
            l.setBackgroundColor(0xFF070B1C);
            int p = (int) (16 * getResources().getDisplayMetrics().density);
            l.setPadding(p,p,p,p);
            TextView title = new TextView(this);
            title.setTextColor(0xFFFFFFFF);
            title.setTextSize(20);
            title.setText("Link To GoOS 1™ failed to start");
            l.addView(title);
            TextView hint = new TextView(this);
            hint.setTextColor(0xFFB4C0F0);
            hint.setText("\nTap Copy error and send it to GoSo support. You can still use the web Link To GoOS page from your PC.\n");
            l.addView(hint);
            final String details = String.valueOf(t) + "\n\n" + android.util.Log.getStackTraceString(t);
            TextView tv = new TextView(this);
            tv.setTextColor(0xFFFFFFFF);
            tv.setText(details);
            tv.setTextIsSelectable(true);
            android.widget.Button copy = new android.widget.Button(this);
            copy.setText("Copy error");
            copy.setOnClickListener(v -> {
                try {
                    android.content.ClipboardManager cm = (android.content.ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                    cm.setPrimaryClip(android.content.ClipData.newPlainText("Link To GoOS error", details));
                    Toast.makeText(this, "Error copied.", Toast.LENGTH_SHORT).show();
                } catch (Throwable ignored) {}
            });
            l.addView(copy);
            android.widget.ScrollView sv = new android.widget.ScrollView(this);
            sv.addView(tv);
            l.addView(sv);
            setContentView(l);
        } catch (Throwable ignored) { }
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        handleIntent(intent);
    }

    private void handleIntent(Intent intent) {
        if (intent != null && intent.getData() != null && "goos".equalsIgnoreCase(intent.getData().getScheme())) {
            handlePairUri(intent.getData().toString());
        }
    }

    @Override
    protected void onStart() {
        super.onStart();
        startPolling();
        refreshStatusAsync();
    }

    @Override
    protected void onStop() {
        super.onStop();
        polling = false;
        if (poller != null) {
            try { poller.shutdownNow(); } catch (Throwable ignored) {}
            poller = null;
        }
    }

    private void startPolling() {
        if (poller != null) return;
        polling = true;
        poller = Executors.newSingleThreadScheduledExecutor();
        poller.scheduleWithFixedDelay(() -> {
            try {
                if (!PhonePrefs.paired(this)) return;
                pushHeartbeat();
                fetchCommands();
            } catch (Throwable ignored) {}
        }, 200, 3000, TimeUnit.MILLISECONDS);
    }

    private void openScanner() {
        ScanOptions options = new ScanOptions();
        options.setPrompt("Scan the QR code shown in Link To GoOS 1™ / Connect to Desktop");
        options.setBeepEnabled(false);
        options.setOrientationLocked(false);
        scanLauncher.launch(options);
    }

    private void handlePairUri(String raw) {
        try {
            Uri uri = Uri.parse(raw.trim());
            String host = uri.getQueryParameter("host");
            String portStr = uri.getQueryParameter("port");
            String code = uri.getQueryParameter("code");
            if (host == null || code == null) {
                // Maybe raw host/code pasted
                toast("That QR code is not a GoOS pairing QR. Use the QR shown in Link To GoOS 1™.");
                return;
            }
            int port = 47806;
            try { if (portStr != null) port = Integer.parseInt(portStr); } catch (Throwable ignored) {}
            hostBox.setText(host);
            codeBox.setText(code);
            doPair(host, port, code);
        } catch (Throwable t) {
            log("Scan error: " + t.getMessage());
        }
    }

    private void manualPair() {
        String host = hostBox.getText().toString().trim();
        String code = codeBox.getText().toString().trim();
        if (host.isEmpty() || code.isEmpty()) {
            toast("Enter the PC IP and the 6-digit pair code shown in GoOS.");
            return;
        }
        if (host.startsWith("goos://")) {
            handlePairUri(host);
            return;
        }
        doPair(host, 47806, code);
    }

    private void doPair(String host, int port, String code) {
        log("Pairing with " + host + ":" + port + " ...");
        statusText.setText("Pairing...");
        new Thread(() -> {
            try {
                DeviceStatus ds = DeviceStatus.collect(this);
                JSONObject body = new JSONObject();
                body.put("code", code);
                body.put("name", ds.name);
                body.put("battery", ds.battery);
                body.put("wifi", ds.wifi);
                body.put("bluetooth", ds.bluetooth);
                body.put("carrier", ds.carrier);
                String base = GoOsHttp.base(host, port);
                JSONObject res = GoOsHttp.postJson(base + "/pair", body, 10000);
                String token = res.optString("token", "");
                if (token.isEmpty()) throw new Exception("No token in reply");
                PhonePrefs.save(this, host, port, code, token);
                ui.post(() -> {
                    updateStatusUi();
                    log("Paired successfully with GoOS at " + host + ":" + port + ".");
                    toast("Phone linked to GoOS!");
                    refreshStatusAsync();
                });
            } catch (Throwable t) {
                ui.post(() -> {
                    statusText.setText("Not linked (pairing failed)");
                    log("Pairing failed: " + t.getMessage());
                    toast("Pairing failed. Check Wi-Fi and the pair code.");
                });
            }
        }).start();
    }

    private void sendHeartbeatNow() {
        new Thread(() -> {
            try { if (PhonePrefs.paired(this)) pushHeartbeat(); } catch (Throwable ignored) {}
        }).start();
    }

    private void pushHeartbeat() throws Exception {
        String host = PhonePrefs.host(this), token = PhonePrefs.token(this);
        int port = PhonePrefs.port(this);
        DeviceStatus ds = DeviceStatus.collect(this);
        JSONObject body = new JSONObject();
        body.put("name", ds.name);
        body.put("battery", ds.battery);
        body.put("wifi", ds.wifi);
        body.put("bluetooth", ds.bluetooth);
        body.put("carrier", ds.carrier);
        GoOsHttp.postJson(GoOsHttp.base(host, port) + "/heartbeat?token=" + GoOsHttp.enc(token), body, 5000);
        final String info = "🔋 Battery: " + (ds.battery >= 0 ? ds.battery + "%" : "—") + "\n" +
                "📶 Wi-Fi: " + (ds.wifi == null || ds.wifi.isEmpty() ? "—" : ds.wifi) + "\n" +
                "🔵 Bluetooth: " + (ds.bluetooth == null || ds.bluetooth.isEmpty() ? "—" : ds.bluetooth) + "\n" +
                "📡 Network: " + (ds.carrier == null || ds.carrier.isEmpty() ? "—" : ds.carrier) + "\n" +
                "📱 Device: " + ds.name;
        ui.post(() -> phoneInfoText.setText(info));
    }

    private void fetchCommands() throws Exception {
        if (!PhonePrefs.paired(this)) return;
        String host = PhonePrefs.host(this), token = PhonePrefs.token(this);
        int port = PhonePrefs.port(this);
        JSONObject res = GoOsHttp.getJson(GoOsHttp.base(host, port) + "/status?token=" + GoOsHttp.enc(token), 5000);
        JSONArray cmds = res.optJSONArray("commands");
        if (cmds == null) return;
        for (int i = 0; i < cmds.length(); i++) {
            try {
                JSONObject c = new JSONObject(cmds.optString(i, "{}"));
                String type = c.optString("type", "");
                ui.post(() -> {
                    if ("start_screen".equals(type)) requestScreenShare();
                    else if ("share_wallpaper".equals(type)) shareWallpaper();
                    else if ("pick_file".equals(type)) fileLauncher.launch(new String[]{"*/*"});
                    else if ("open_url".equals(type)) {
                        String url = c.optString("url", "");
                        if (!url.isEmpty()) openUrl(url);
                    } else if ("open_app".equals(type)) {
                        String pkg = c.optString("pkg", "");
                        String url = c.optString("url", "");
                        if (!openApp(pkg) && !url.isEmpty()) openUrl(url);
                    }
                    if (!type.isEmpty()) log("GoOS request: " + type);
                });
            } catch (Throwable ignored) {}
        }
    }

    private void refreshStatusAsync() {
        new Thread(() -> {
            try {
                String host = PhonePrefs.host(this), token = PhonePrefs.token(this);
                if (token.isEmpty()) return;
                int port = PhonePrefs.port(this);
                String base = GoOsHttp.base(host, port);
                GoOsHttp.getJson(base + "/ping", 4000);
            } catch (Throwable ignored) {}
        }).start();
    }

    private void updateStatusUi() {
        try { LinkToGoosWidget.requestRefresh(this); } catch (Throwable ignored) {}
        if (PhonePrefs.paired(this)) {
            String base = GoOsHttp.base(PhonePrefs.host(this), PhonePrefs.port(this));
            statusText.setText("● Linked to GoOS at " + base);
        } else {
            statusText.setText("Not linked yet. Scan the QR code shown in Link To GoOS 1™ on your PC.");
            phoneInfoText.setText("🔋 Battery: —\n📶 Wi-Fi: —\n🔵 Bluetooth: —\n📡 Network: —");
        }
    }

    private void requestScreenShare() {
        if (!PhonePrefs.paired(this)) { toast("Pair with GoOS first."); return; }
        try {
            android.media.projection.MediaProjectionManager mpm =
                    (android.media.projection.MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
            if (mpm == null) { toast("Screen capture not supported on this device."); return; }
            screenLauncher.launch(mpm.createScreenCaptureIntent());
        } catch (Throwable t) {
            log("Screen share error: " + t.getMessage());
        }
    }

    private void startScreenService(int resultCode, Intent data) {
        try {
            Intent svc = new Intent(this, ScreenShareService.class);
            svc.setAction(ScreenShareService.ACTION_START);
            svc.putExtra("resultCode", resultCode);
            svc.putExtra("data", data);
            svc.putExtra("host", PhonePrefs.host(this));
            svc.putExtra("port", PhonePrefs.port(this));
            svc.putExtra("token", PhonePrefs.token(this));
            ContextCompat.startForegroundService(this, svc);
            log("Screen sharing started — streaming to Link To GoOS 1™.");
        } catch (Throwable t) {
            log("Could not start screen service: " + t.getMessage());
        }
    }

    private void shareWallpaper() {
        if (!PhonePrefs.paired(this)) { toast("Pair with GoOS first."); return; }
        log("Sending phone wallpaper...");
        new Thread(() -> {
            try {
                android.app.WallpaperManager wm = android.app.WallpaperManager.getInstance(this);
                Drawable d = wm.getDrawable();
                if (d == null) throw new Exception("No wallpaper");
                int w = Math.min(1080, Math.max(1, d.getIntrinsicWidth() > 0 ? d.getIntrinsicWidth() : 720));
                int h = Math.min(1920, Math.max(1, d.getIntrinsicHeight() > 0 ? d.getIntrinsicHeight() : 1280));
                Bitmap bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888);
                android.graphics.Canvas canvas = new android.graphics.Canvas(bmp);
                d.setBounds(0, 0, w, h);
                d.draw(canvas);
                ByteArrayOutputStream bos = new ByteArrayOutputStream();
                bmp.compress(Bitmap.CompressFormat.JPEG, 88, bos);
                byte[] bytes = bos.toByteArray();
                GoOsHttp.postBytes(GoOsHttp.base(PhonePrefs.host(this), PhonePrefs.port(this)) + "/wallpaper?token=" + GoOsHttp.enc(PhonePrefs.token(this)), bytes, "image/jpeg", 15000);
                ui.post(() -> log("Wallpaper sent (" + bytes.length + " bytes)."));
            } catch (Throwable t) {
                ui.post(() -> log("Wallpaper failed: " + t.getMessage()));
            }
        }).start();
    }

    private void uploadFile(Uri uri) {
        if (!PhonePrefs.paired(this)) { toast("Pair with GoOS first."); return; }
        new Thread(() -> {
            try {
                String name = "phone-file.bin";
                try (android.database.Cursor c = getContentResolver().query(uri, null, null, null, null)) {
                    if (c != null && c.moveToFirst()) {
                        int idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                        if (idx >= 0) {
                            String n = c.getString(idx);
                            if (n != null && !n.isEmpty()) name = n;
                        }
                    }
                }
                byte[] bytes;
                try (InputStream in = getContentResolver().openInputStream(uri)) {
                    if (in == null) throw new Exception("Cannot open file");
                    ByteArrayOutputStream bos = new ByteArrayOutputStream();
                    byte[] buf = new byte[8192];
                    int n; int total = 0;
                    while ((n = in.read(buf)) > 0) {
                        total += n;
                        if (total > MAX_FILE) throw new Exception("File is larger than 32 MB");
                        bos.write(buf, 0, n);
                    }
                    bytes = bos.toByteArray();
                }
                final String fileName = name;
                JSONObject res = GoOsHttp.postBytes(
                        GoOsHttp.base(PhonePrefs.host(this), PhonePrefs.port(this)) + "/file?token=" + GoOsHttp.enc(PhonePrefs.token(this)) + "&name=" + GoOsHttp.enc(fileName),
                        bytes, "application/octet-stream", 30000);
                ui.post(() -> {
                    log("File sent: " + fileName + " (" + bytes.length + " bytes) -> " + res.optString("saved", "GoOS PhoneLink/Files"));
                    toast("File sent to GoOS");
                });
            } catch (Throwable t) {
                ui.post(() -> { log("File failed: " + t.getMessage()); toast("File send failed: " + t.getMessage()); });
            }
        }).start();
    }

    private void openRemoteDesktop() {
        if (!PhonePrefs.paired(this)) { toast("Pair with GoOS first."); return; }
        Intent i = new Intent(this, RemoteDesktopActivity.class);
        startActivity(i);
    }

    private void unlockGoOs() {
        if (!PhonePrefs.paired(this)) { toast("Pair with GoOS first."); return; }
        new Thread(() -> {
            try {
                GoOsHttp.postJson(GoOsHttp.base(PhonePrefs.host(this), PhonePrefs.port(this)) + "/unlock?token=" + GoOsHttp.enc(PhonePrefs.token(this)), new JSONObject(), 8000);
                ui.post(() -> { log("Unlock request sent to GoOS."); toast("GoOS unlock sent"); });
            } catch (Throwable t) {
                ui.post(() -> log("Unlock failed: " + t.getMessage()));
            }
        }).start();
    }

    private void openMessenger() {
        if (!openApp("com.facebook.orca")) openUrl("https://www.messenger.com/");
    }

    private boolean openApp(String pkg) {
        try {
            if (TextUtils.isEmpty(pkg)) return false;
            Intent i = getPackageManager().getLaunchIntentForPackage(pkg);
            if (i == null) return false;
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            startActivity(i);
            return true;
        } catch (Throwable t) { return false; }
    }

    private void openUrl(String url) {
        try {
            Intent i = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            startActivity(i);
        } catch (Throwable t) { log("No browser available: " + t.getMessage()); }
    }

    private void log(String s) {
        long now = System.currentTimeMillis();
        String time = new SimpleDateFormat("HH:mm:ss", Locale.US).format(new Date());
        runOnUiThread(() -> {
            try {
                String cur = logText.getText() == null ? "" : logText.getText().toString();
                String merged = "[" + time + "] " + s + (cur.isEmpty() || cur.equals("Ready.") ? "" : "\n" + cur);
                String[] lines = merged.split("\n");
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Math.min(lines.length, 14); i++) {
                    if (i > 0) sb.append("\n");
                    sb.append(lines[i]);
                }
                logText.setText(sb.toString());
            } catch (Throwable ignored) {}
        });
    }

    private void toast(String s) {
        try { Toast.makeText(this, s, Toast.LENGTH_SHORT).show(); } catch (Throwable ignored) {}
    }
}
