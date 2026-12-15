package com.goso.goton;

import android.app.AlertDialog;
import android.content.Intent;
import android.content.SharedPreferences;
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

import java.io.File;
import java.util.ArrayList;

public class MainActivity extends AppCompatActivity {

    private static final String PREFS = "goton_prefs";
    private static final String KEY_GAMES = "games_json";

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

        btnAdd.setOnClickListener(v -> showAddDialog());
        btnRemove.setOnClickListener(v -> removeSelected());
        btnLaunch.setOnClickListener(v -> launchSelected());
        btnSettings.setOnClickListener(v -> startActivity(new Intent(this, SettingsActivity.class)));
        btnAbout.setOnClickListener(v -> startActivity(new Intent(this, AboutActivity.class)));
        btnImport.setOnClickListener(v -> showImportInfo());

        loadGames();
        refreshList();
        updateRuntimeStatus();
    }

    @Override
    protected void onResume() {
        super.onResume();
        updateRuntimeStatus();
    }

    private void updateRuntimeStatus() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
        File f = new File(runtimePath);
        if (f.exists() && f.isDirectory()) {
            runtimeStatus.setText("Runtime: found at " + runtimePath);
        } else {
            runtimeStatus.setText("Runtime: not installed (import GoTon runtime bundle to " + runtimePath + ")");
        }
    }

    private String defaultRuntimePath() {
        File base = getExternalFilesDir(null);
        if (base == null) base = new File(Environment.getExternalStorageDirectory(), "GoTon");
        return new File(base, "runtime").getAbsolutePath();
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
                            "\n\nTo play Windows games on Android 12–16 you need to import a GoTon runtime bundle (Wine + Box64 + DXVK + VKD3D-Proton, arm64).\n\n" +
                            "You can build/package the runtime using the GoOS/GoTon Docker tools, then copy it to this device.\n\n" +
                            "Game: " + g.name + "\nPath: " + g.path +
                            "\n\nPlanned launch config:\nDXVK=" + dxvk + " VKD3D=" + vkd3d + " ESYNC=" + esync + " FSYNC=" + fsync +
                            "\nDriver=" + driver + "\nBox64=" + box64 +
                            "\nPrefix=" + prefixPath)
                    .setPositiveButton("OK", null)
                    .show();
            statusText.setText("Runtime missing. Import GoTon runtime to launch.");
            return;
        }

        // Runtime exists: attempt to hand off to a runtime launcher intent (integration point).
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

        try {
            startActivity(intent);
            statusText.setText("Launch intent sent for: " + g.name);
        } catch (Exception e) {
            // Fallback: show the prepared command/config
            new AlertDialog.Builder(this)
                    .setTitle("Launch Prepared")
                    .setMessage("GoTon runtime found, but no external runtime handler accepted the launch intent on this device.\n\n" +
                            "Game: " + g.name + "\nEXE: " + g.path +
                            "\nRuntime: " + runtimePath +
                            "\nPrefix: " + prefixPath +
                            "\nDXVK=" + dxvk + ", VKD3D=" + vkd3d + ", ESYNC=" + esync + ", FSYNC=" + fsync +
                            "\nDriver=" + driver + ", Box64=" + box64 +
                            "\n\nIntegration point: connect this intent to your bundled Wine/Box64 runtime activity (e.g. Winlator-based GoTon runtime module).")
                    .setPositiveButton("OK", null)
                    .show();
            statusText.setText("Runtime found. Configure runtime handler integration.");
        }
    }

    private void showImportInfo() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String runtimePath = prefs.getString("runtime_path", defaultRuntimePath());
        new AlertDialog.Builder(this)
                .setTitle("Import GoTon Runtime")
                .setMessage("To enable Windows game execution on Android 12–16 (arm64), place the GoTon runtime bundle at:\n\n" +
                        runtimePath + "\n\n" +
                        "The runtime bundle should include:\n" +
                        "- Wine (Android/arm64 build)\n" +
                        "- Box64 / FEX (x86_64 emulation)\n" +
                        "- DXVK + VKD3D-Proton\n" +
                        "- GoTon config and scripts\n\n" +
                        "Build the bundle using the GoOS/GoTon tools in this repo (Docker). Then copy it to your device storage.")
                .setPositiveButton("OK", null)
                .show();
    }

    private void refreshList() {
        display.clear();
        for (GameEntry g : games) {
            display.add(g.name + "  —  " + g.path);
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
            // Seed with example entries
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
