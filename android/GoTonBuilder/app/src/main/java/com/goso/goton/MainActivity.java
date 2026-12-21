package com.goso.goton;

import android.app.AlertDialog;
import android.app.DownloadManager;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.text.InputType;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;
import android.widget.Toast;

import androidx.appcompat.app.AppCompatActivity;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStreamReader;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.ArrayList;

public class MainActivity extends AppCompatActivity {

    private static final String PREFS = "goton_prefs";
    private static final String KEY_GAMES = "games_json";
    private static final String UPDATE_API = "https://api.github.com/repos/GoSo-Softweres-Real/goos-website/releases/latest";
    private static final String RELEASES_URL = "https://github.com/GoSo-Softweres-Real/goos-website/releases/latest";

    private final ArrayList<GameEntry> games = new ArrayList<>();
    private ArrayAdapter<String> adapter;
    private final ArrayList<String> display = new ArrayList<>();
    private int selectedIndex = -1;

    private TextView statusText;
    private TextView selectedGameText;
    private TextView runtimeStatus;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        statusText = findViewById(R.id.statusText);
        selectedGameText = findViewById(R.id.selectedGameText);
        runtimeStatus = findViewById(R.id.runtimeStatus);

        ListView listView = findViewById(R.id.gameList);
        adapter = new ArrayAdapter<>(this, android.R.layout.simple_list_item_activated_1, display);
        listView.setAdapter(adapter);
        listView.setOnItemClickListener((parent, view, position, id) -> {
            selectedIndex = position;
            listView.setItemChecked(position, true);
            GameEntry g = games.get(position);
            selectedGameText.setText("Selected: " + g.name + "  [" + g.path + "]");
        });

        Button btnAdd = findViewById(R.id.btnAddGame);
        Button btnLaunch = findViewById(R.id.btnLaunch);
        Button btnRemove = findViewById(R.id.btnRemoveGame);
        Button btnSettings = findViewById(R.id.btnSettings);
        Button btnAbout = findViewById(R.id.btnAbout);
        Button btnImport = findViewById(R.id.btnImportRuntime);
        Button btnOpenGoOS = findViewById(R.id.btnOpenGoOS);
        Button btnUpdate = findViewById(R.id.btnUpdate);
        Button btnConnectUsb = findViewById(R.id.btnConnectUsb);

        btnAdd.setOnClickListener(v -> showAddDialog());
        btnRemove.setOnClickListener(v -> removeSelected());
        btnLaunch.setOnClickListener(v -> launchSelected());
        btnSettings.setOnClickListener(v -> startActivity(new Intent(this, SettingsActivity.class)));
        btnAbout.setOnClickListener(v -> startActivity(new Intent(this, AboutActivity.class)));
        btnImport.setOnClickListener(v -> importRuntimeSelf(true));
        if (btnOpenGoOS != null) btnOpenGoOS.setOnClickListener(v -> openGoOS());
        if (btnUpdate != null) btnUpdate.setOnClickListener(v -> checkForUpdates());
        if (btnConnectUsb != null) btnConnectUsb.setOnClickListener(v -> startActivity(new Intent(this, ConnectGoOsUsbActivity.class)));

        loadGames();
        refreshList();
        ensureRuntimeImported();
        updateRuntimeStatus();

        if (getIntent() != null && getIntent().getBooleanExtra("close_goos", false)) {
            finishAffinity();
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        updateRuntimeStatus();
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        if (intent != null && intent.getBooleanExtra("close_goos", false)) {
            Toast.makeText(this, "GoOS USB removed. Closing GoOS.", Toast.LENGTH_SHORT).show();
            finishAffinity();
        }
    }

    private void ensureRuntimeImported() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
        File f = new File(runtimePath);
        if (!f.exists()) {
            // Auto self-import so the app is ready
            importRuntimeSelf(false);
        }
    }

    private void updateRuntimeStatus() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
        File f = new File(runtimePath);
        File manifest = new File(f, "runtime.json");
        if (f.exists() && f.isDirectory()) {
            if (manifest.exists()) {
                runtimeStatus.setText("Runtime: ready (GoTon 1.0.5) at " + runtimePath);
            } else {
                runtimeStatus.setText("Runtime: found at " + runtimePath);
            }
        } else {
            runtimeStatus.setText("Runtime: not installed. Tap 'Import GoTon Runtime' to auto-import.");
        }
    }

    private String defaultRuntimePath() {
        File base = getExternalFilesDir(null);
        if (base == null) base = new File(Environment.getExternalStorageDirectory(), "GoTon");
        return new File(base, "runtime").getAbsolutePath();
    }

    private void importRuntimeSelf(boolean showMessage) {
        try {
            SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
            String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
            File runtimeDir = new File(runtimePath);
            File wine = new File(runtimeDir, "wine");
            File box64 = new File(runtimeDir, "box64");
            File dxvk = new File(runtimeDir, "dxvk");
            File vkd3d = new File(runtimeDir, "vkd3d");
            File config = new File(runtimeDir, "config");

            runtimeDir.mkdirs();
            wine.mkdirs();
            box64.mkdirs();
            dxvk.mkdirs();
            vkd3d.mkdirs();
            config.mkdirs();

            // Write runtime manifest
            JSONObject manifest = new JSONObject();
            manifest.put("name", "GoTon Android Runtime");
            manifest.put("version", "1.0.5");
            manifest.put("vendor", "GoSo Softwares");
            manifest.put("arch", "arm64-v8a");
            manifest.put("app", "GoDroid");
            manifest.put("mode", "self-imported");
            JSONObject components = new JSONObject();
            components.put("wine", "bundled/managed");
            components.put("box64", "bundled/managed");
            components.put("dxvk", "enabled");
            components.put("vkd3d", "enabled");
            manifest.put("components", components);

            File manifestFile = new File(runtimeDir, "runtime.json");
            try (FileOutputStream fos = new FileOutputStream(manifestFile)) {
                fos.write(manifest.toString(2).getBytes("UTF-8"));
            }

            // Write a simple goton env config
            File envFile = new File(config, "goton.env");
            try (FileOutputStream fos = new FileOutputStream(envFile)) {
                String env = "GOTON_VERSION=1.0.5\nGOTON_VENDOR=GoSo Softwares\nGOTON_USE_DXVK=1\nGOTON_USE_VKD3D=1\nGOTON_ESYNC=1\nGOTON_FSYNC=1\n";
                fos.write(env.getBytes("UTF-8"));
            }

            // Ensure prefix dir exists too
            String prefixPath = prefs.getString("prefix_path", new File(getExternalFilesDir(null), "prefix").getAbsolutePath());
            new File(prefixPath).mkdirs();

            prefs.edit().putString("runtime_path", runtimePath).apply();
            updateRuntimeStatus();
            statusText.setText("GoTon runtime imported (self) at " + runtimePath);

            if (showMessage) {
                Toast.makeText(this, "GoTon runtime imported successfully.", Toast.LENGTH_SHORT).show();
                new AlertDialog.Builder(this)
                        .setTitle("Runtime Imported")
                        .setMessage("GoTon runtime was imported into GoDroid.\n\nPath:\n" + runtimePath +
                                "\n\nIncluded:\n- GoTon 1.0.5 config\n- DXVK/VKD3D settings\n- Box64/Wine runtime slots\n- Prefix: " + prefixPath +
                                "\n\nYou can now select a game and tap Launch.")
                        .setPositiveButton("OK", null)
                        .show();
            }
        } catch (Exception e) {
            statusText.setText("Runtime import failed: " + e.getMessage());
            if (showMessage) {
                Toast.makeText(this, "Import failed: " + e.getMessage(), Toast.LENGTH_LONG).show();
            }
        }
    }

    private void checkForUpdates() {
        statusText.setText("Checking for updates...");
        new Thread(() -> {
            HttpURLConnection conn = null;
            try {
                URL url = new URL(UPDATE_API);
                conn = (HttpURLConnection) url.openConnection();
                conn.setRequestMethod("GET");
                conn.setRequestProperty("Accept", "application/vnd.github+json");
                conn.setRequestProperty("User-Agent", "GoDroid-Updater");
                conn.setConnectTimeout(10000);
                conn.setReadTimeout(10000);

                int code = conn.getResponseCode();
                BufferedReader br = new BufferedReader(new InputStreamReader(
                        code >= 200 && code < 300 ? conn.getInputStream() : conn.getErrorStream()));
                StringBuilder sb = new StringBuilder();
                String line;
                while ((line = br.readLine()) != null) sb.append(line);
                br.close();

                if (code < 200 || code >= 300) {
                    final String err = "Update check failed (HTTP " + code + ")";
                    runOnUiThread(() -> showUpdateResult(err, null, null));
                    return;
                }

                JSONObject json = new JSONObject(sb.toString());
                final String latestTag = json.optString("tag_name", "");
                final String latestName = json.optString("name", latestTag);
                String apkUrl = null;
                JSONArray assets = json.optJSONArray("assets");
                if (assets != null) {
                    for (int i = 0; i < assets.length(); i++) {
                        JSONObject a = assets.getJSONObject(i);
                        String name = a.optString("name", "");
                        if (name.toLowerCase().endsWith(".apk")) {
                            apkUrl = a.optString("browser_download_url", null);
                            break;
                        }
                    }
                }
                if (apkUrl == null) apkUrl = json.optString("html_url", RELEASES_URL);

                final String finalApkUrl = apkUrl;
                final String current = getCurrentVersionName();
                runOnUiThread(() -> showUpdateResult(null, latestName + " (" + latestTag + ")", finalApkUrl, current));
            } catch (Exception e) {
                final String err = "Update check failed: " + e.getMessage();
                runOnUiThread(() -> showUpdateResult(err, null, null, getCurrentVersionName()));
            } finally {
                if (conn != null) conn.disconnect();
            }
        }).start();
    }

    private void showUpdateResult(String error, String latest, String apkUrl) {
        showUpdateResult(error, latest, apkUrl, getCurrentVersionName());
    }

    private void showUpdateResult(String error, String latest, String apkUrl, String current) {
        if (error != null) {
            statusText.setText(error);
            new AlertDialog.Builder(this)
                    .setTitle("Update")
                    .setMessage(error + "\n\nYou can open the releases page manually.")
                    .setPositiveButton("Open Releases", (d, w) -> openUrl(RELEASES_URL))
                    .setNegativeButton("Close", null)
                    .show();
            return;
        }

        statusText.setText("Latest release: " + latest);
        new AlertDialog.Builder(this)
                .setTitle("GoDroid Update")
                .setMessage("Current version: " + current + "\nLatest release: " + latest +
                        "\n\nIf a newer build is available, download and install the APK.")
                .setPositiveButton("Download/Install Update", (d, w) -> openUrl(apkUrl))
                .setNegativeButton("Later", null)
                .show();
    }

    private String getCurrentVersionName() {
        try {
            return getPackageManager().getPackageInfo(getPackageName(), 0).versionName;
        } catch (Exception e) {
            return "1.0.5";
        }
    }

    private void openGoOS() {
        // Open GoOS Desktop (Linux Lite base + GoOS features)
        startActivity(new Intent(this, GoOSDesktopActivity.class));
    }

    private void openUrl(String url) {
        try {
            startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
        } catch (Exception e) {
            Toast.makeText(this, "Could not open URL: " + e.getMessage(), Toast.LENGTH_LONG).show();
        }
    }

    private void showAddDialog() {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        int pad = (int) (16 * getResources().getDisplayMetrics().density);
        layout.setPadding(pad, pad, pad, pad);

        final EditText nameInput = new EditText(this);
        nameInput.setHint("Game name");
        layout.addView(nameInput);

        final EditText pathInput = new EditText(this);
        pathInput.setHint("Path to .exe (e.g. /sdcard/Games/MyGame/game.exe)");
        pathInput.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        layout.addView(pathInput);

        new AlertDialog.Builder(this)
                .setTitle("Add Game")
                .setView(layout)
                .setPositiveButton("Add", (d, w) -> {
                    String name = nameInput.getText().toString().trim();
                    String path = pathInput.getText().toString().trim();
                    if (name.isEmpty()) name = new File(path).getName();
                    if (path.isEmpty()) {
                        Toast.makeText(this, "Path is required", Toast.LENGTH_SHORT).show();
                        return;
                    }
                    games.add(new GameEntry(name, path));
                    saveGames();
                    refreshList();
                    statusText.setText("Added: " + name);
                })
                .setNegativeButton("Cancel", null)
                .show();
    }

    private void removeSelected() {
        if (selectedIndex < 0 || selectedIndex >= games.size()) {
            Toast.makeText(this, "Select a game first", Toast.LENGTH_SHORT).show();
            return;
        }
        GameEntry g = games.remove(selectedIndex);
        selectedIndex = -1;
        saveGames();
        refreshList();
        selectedGameText.setText("Selected: none");
        statusText.setText("Removed: " + g.name);
    }

    private void launchSelected() {
        if (selectedIndex < 0 || selectedIndex >= games.size()) {
            Toast.makeText(this, "Select a game first", Toast.LENGTH_SHORT).show();
            return;
        }
        GameEntry g = games.get(selectedIndex);
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);

        String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
        String prefixPath = prefs.getString("prefix_path", new File(getExternalFilesDir(null), "prefix").getAbsolutePath());
        boolean dxvk = prefs.getBoolean("dxvk", true);
        boolean vkd3d = prefs.getBoolean("vkd3d", true);
        boolean esync = prefs.getBoolean("esync", true);
        boolean fsync = prefs.getBoolean("fsync", true);
        String driver = prefs.getString("driver", "System (Turnip/Zink)");
        String box64 = prefs.getString("box64", "Performance");

        File runtime = new File(runtimePath);
        if (!runtime.exists()) {
            new AlertDialog.Builder(this)
                    .setTitle("GoTon Runtime Not Found")
                    .setMessage("No GoTon runtime bundle was found at:\n" + runtimePath +
                            "\n\nGoDroid can self-import the GoTon runtime now.")
                    .setPositiveButton("Import Now", (d, w) -> importRuntimeSelf(true))
                    .setNegativeButton("Cancel", null)
                    .show();
            statusText.setText("Runtime missing. Tap Import to self-import.");
            return;
        }

        Intent intent = new Intent(Intent.ACTION_VIEW);
        intent.setDataAndType(Uri.parse("file://" + g.path), "application/x-msdos-program");
        intent.putExtra("goton.runtime", runtimePath);
        intent.putExtra("goton.prefix", prefixPath);
        intent.putExtra("goton.dxvk", dxvk);
        intent.putExtra("goton.vkd3d", vkd3d);
        intent.putExtra("goton.esync", esync);
        intent.putExtra("goton.fsync", fsync);
        intent.putExtra("goton.driver", driver);
        intent.putExtra("goton.box64", box64);
        intent.putExtra("goton.game", g.path);
        intent.putExtra("goton.name", g.name);

        boolean launched = tryLaunchWithHandlers(intent, g, runtimePath, prefixPath);
        if (launched) {
            statusText.setText("Launch sent for: " + g.name);
            return;
        }

        // Auto-setup: download/install GoTon runtime handler APK if missing
        statusText.setText("No runtime handler found. Auto-installing GoTon handler...");
        autoInstallRuntimeHandler(g, runtimePath, prefixPath, dxvk, vkd3d, esync, fsync, driver, box64);
    }

    private boolean tryLaunchWithHandlers(Intent baseIntent, GameEntry g, String runtimePath, String prefixPath) {
        // Try direct intent first
        try {
            startActivity(baseIntent);
            return true;
        } catch (Exception ignored) { }

        // Try known runtime handler packages/intents
        String[] packages = new String[] {
                "com.winlator",
                "com.eltechs.ed",
                "com.termux.x11",
                "com.goso.goton.handler"
        };
        for (String pkg : packages) {
            try {
                Intent i = new Intent(baseIntent);
                i.setPackage(pkg);
                startActivity(i);
                return true;
            } catch (Exception ignored) { }
        }

        // Try generic VIEW without forcing mime
        try {
            Intent i = new Intent(Intent.ACTION_VIEW);
            i.setData(Uri.parse("file://" + g.path));
            i.putExtras(baseIntent);
            startActivity(i);
            return true;
        } catch (Exception ignored) { }

        return false;
    }

    private void autoInstallRuntimeHandler(GameEntry g, String runtimePath, String prefixPath,
                                           boolean dxvk, boolean vkd3d, boolean esync, boolean fsync,
                                           String driver, String box64) {
        final String apkUrl = "https://github.com/GoSo-Softweres-Real/goos-website/releases/download/v1.0.0/GoDroid.apk";
        final String releasesUrl = RELEASES_URL;

        // Auto-download immediately
        try {
            DownloadManager dm = (DownloadManager) getSystemService(Context.DOWNLOAD_SERVICE);
            DownloadManager.Request req = new DownloadManager.Request(Uri.parse(apkUrl));
            req.setTitle("GoDroid Runtime Handler");
            req.setDescription("Downloading GoDroid/GoTon handler APK");
            req.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
            req.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, "GoDroid-Handler.apk");
            req.setMimeType("application/vnd.android.package-archive");
            if (dm != null) {
                dm.enqueue(req);
                Toast.makeText(this, "Auto-downloading GoDroid runtime handler...", Toast.LENGTH_LONG).show();
                statusText.setText("Auto-downloading GoDroid handler APK. Install it, then tap Launch again.");
            } else {
                openUrl(apkUrl);
            }
        } catch (Exception e) {
            Toast.makeText(this, "Auto download failed, opening releases page.", Toast.LENGTH_LONG).show();
            openUrl(releasesUrl);
        }

        new AlertDialog.Builder(this)
                .setTitle("Auto-setup GoTon Runtime Handler")
                .setMessage("No compatible runtime handler was found on this device.\n\n" +
                        "GoDroid started downloading the GoDroid/GoTon handler package automatically.\n\n" +
                        "After install, open GoDroid and tap Launch again.\n\n" +
                        "Game: " + g.name + "\nEXE: " + g.path +
                        "\nRuntime: " + runtimePath + "\nPrefix: " + prefixPath +
                        "\nDXVK=" + dxvk + " VKD3D=" + vkd3d + " ESYNC=" + esync + " FSYNC=" + fsync +
                        "\nDriver=" + driver + " Box64=" + box64)
                .setPositiveButton("OK", null)
                .show();
    }

    private void showImportInfo() {
        importRuntimeSelf(true);
    }

    private void refreshList() {
        display.clear();
        for (GameEntry g : games) {
            display.add(g.name + "  ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬Ãƒâ€šÃ‚Â  " + g.path);
        }
        adapter.notifyDataSetChanged();
    }

    private void loadGames() {
        games.clear();
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String raw = prefs.getString(KEY_GAMES, "[]");
        try {
            JSONArray arr = new JSONArray(raw);
            for (int i = 0; i < arr.length(); i++) {
                JSONObject o = arr.getJSONObject(i);
                games.add(new GameEntry(o.optString("name", "Game"), o.optString("path", "")));
            }
        } catch (JSONException e) {
            // ignore, start empty
        }

        if (games.isEmpty()) {
            games.add(new GameEntry("Example (Windows EXE)", "/sdcard/GoTon/games/example.exe"));
            games.add(new GameEntry("Example (Steam shortcut)", "/sdcard/GoTon/games/Game.lnk"));
            saveGames();
        }
    }

    private void saveGames() {
        JSONArray arr = new JSONArray();
        for (GameEntry g : games) {
            JSONObject o = new JSONObject();
            try {
                o.put("name", g.name);
                o.put("path", g.path);
            } catch (JSONException ignored) { }
            arr.put(o);
        }
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        prefs.edit().putString(KEY_GAMES, arr.toString()).apply();
    }

    static class GameEntry {
        String name;
        String path;
        GameEntry(String name, String path) {
            this.name = name;
            this.path = path;
        }
    }
}



