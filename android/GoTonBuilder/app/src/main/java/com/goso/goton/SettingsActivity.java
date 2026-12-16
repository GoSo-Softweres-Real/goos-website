package com.goso.goton;

import android.content.SharedPreferences;
import android.os.Bundle;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.Spinner;
import android.widget.Toast;

import androidx.appcompat.app.AppCompatActivity;

import java.io.File;

public class SettingsActivity extends AppCompatActivity {

    private static final String PREFS = "goton_prefs";

    private EditText editRuntimePath;
    private EditText editPrefixPath;
    private CheckBox checkDxvk;
    private CheckBox checkVkd3d;
    private CheckBox checkEsync;
    private CheckBox checkFsync;
    private Spinner spinnerDriver;
    private Spinner spinnerBox64;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_settings);

        editRuntimePath = findViewById(R.id.editRuntimePath);
        editPrefixPath = findViewById(R.id.editPrefixPath);
        checkDxvk = findViewById(R.id.checkDxvk);
        checkVkd3d = findViewById(R.id.checkVkd3d);
        checkEsync = findViewById(R.id.checkEsync);
        checkFsync = findViewById(R.id.checkFsync);
        spinnerDriver = findViewById(R.id.spinnerDriver);
        spinnerBox64 = findViewById(R.id.spinnerBox64);

        String[] drivers = new String[]{"Turnip (Adreno/Snapdragon)", "System (Turnip/Zink)", "Zink + Vulkan", "VirGL", "SwiftShader (CPU)"};
        String[] box64Presets = new String[]{"Performance", "Compatibility", "Balanced", "Debug"};

        spinnerDriver.setAdapter(new ArrayAdapter<>(this, android.R.layout.simple_spinner_dropdown_item, drivers));
        spinnerBox64.setAdapter(new ArrayAdapter<>(this, android.R.layout.simple_spinner_dropdown_item, box64Presets));

        load();

        Button btnSave = findViewById(R.id.btnSaveSettings);
        Button btnBack = findViewById(R.id.btnBackSettings);
        btnSave.setOnClickListener(v -> save());
        btnBack.setOnClickListener(v -> finish());
    }

    private String defaultRuntimePath() {
        File base = getExternalFilesDir(null);
        if (base == null) base = getFilesDir();
        return new File(base, "runtime").getAbsolutePath();
    }

    private String defaultPrefixPath() {
        File base = getExternalFilesDir(null);
        if (base == null) base = getFilesDir();
        return new File(base, "prefix").getAbsolutePath();
    }

    private void load() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        editRuntimePath.setText(prefs.getString("runtime_path", defaultRuntimePath()));
        editPrefixPath.setText(prefs.getString("prefix_path", defaultPrefixPath()));
        checkDxvk.setChecked(prefs.getBoolean("dxvk", true));
        checkVkd3d.setChecked(prefs.getBoolean("vkd3d", true));
        checkEsync.setChecked(prefs.getBoolean("esync", true));
        checkFsync.setChecked(prefs.getBoolean("fsync", true));
        setSpinnerValue(spinnerDriver, prefs.getString("driver", "Turnip (Adreno/Snapdragon)"));
        setSpinnerValue(spinnerBox64, prefs.getString("box64", "Performance"));
    }

    private void save() {
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        prefs.edit()
                .putString("runtime_path", editRuntimePath.getText().toString().trim())
                .putString("prefix_path", editPrefixPath.getText().toString().trim())
                .putBoolean("dxvk", checkDxvk.isChecked())
                .putBoolean("vkd3d", checkVkd3d.isChecked())
                .putBoolean("esync", checkEsync.isChecked())
                .putBoolean("fsync", checkFsync.isChecked())
                .putString("driver", spinnerDriver.getSelectedItem().toString())
                .putString("box64", spinnerBox64.getSelectedItem().toString())
                .apply();
        Toast.makeText(this, "GoTon settings saved", Toast.LENGTH_SHORT).show();
        finish();
    }

    private void setSpinnerValue(Spinner spinner, String value) {
        ArrayAdapter adapter = (ArrayAdapter) spinner.getAdapter();
        if (adapter == null) return;
        for (int i = 0; i < adapter.getCount(); i++) {
            if (value.equals(adapter.getItem(i))) {
                spinner.setSelection(i);
                return;
            }
        }
    }
}
