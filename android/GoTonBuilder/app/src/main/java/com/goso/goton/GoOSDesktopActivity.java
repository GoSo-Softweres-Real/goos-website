package com.goso.goton;

import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Button;
import android.widget.TextView;
import android.widget.Toast;

import androidx.appcompat.app.AppCompatActivity;

public class GoOSDesktopActivity extends AppCompatActivity {

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_goos_desktop);

        TextView status = findViewById(R.id.desktopStatus);
        status.setText("GoOS Desktop (Linux Lite base) â€” GoOS features enabled");
        String usbRoot = getIntent() != null ? getIntent().getStringExtra("usb_root") : null;
        if (usbRoot != null && !usbRoot.isEmpty()) {
            String usbName = getIntent().getStringExtra("usb_name");
            status.setText("Connected to " + (usbName != null ? usbName : "GoSo Gaming Console USB") + "\nUSB root: " + usbRoot + "\nGoOS Desktop (Linux Lite base) â€” GoOS features enabled");
        }

        Button games = findViewById(R.id.deskGames);
        Button goton = findViewById(R.id.deskGoTon);
        Button files = findViewById(R.id.deskFiles);
        Button terminal = findViewById(R.id.deskTerminal);
        Button settings = findViewById(R.id.deskSettings);
        Button update = findViewById(R.id.deskUpdate);
        Button back = findViewById(R.id.deskBack);

        games.setOnClickListener(v -> finish()); // back to main library
        goton.setOnClickListener(v -> {
            Toast.makeText(this, "GoTon 1.0.9 runtime ready (DXVK/VKD3D/Esync/Fsync)", Toast.LENGTH_SHORT).show();
        });
        files.setOnClickListener(v -> {
            try {
                Intent i = new Intent(Intent.ACTION_VIEW);
                i.setDataAndType(Uri.parse("content://com.android.externalstorage.documents/root/primary"), "*/*");
                startActivity(i);
            } catch (Exception e) {
                Toast.makeText(this, "File manager not available: " + e.getMessage(), Toast.LENGTH_SHORT).show();
            }
        });
        terminal.setOnClickListener(v -> {
            // Try to open a terminal app; fallback message
            try {
                Intent i = getPackageManager().getLaunchIntentForPackage("com.termux");
                if (i != null) startActivity(i);
                else Toast.makeText(this, "GoOS Terminal: install Termux for Linux terminal access.", Toast.LENGTH_LONG).show();
            } catch (Exception e) {
                Toast.makeText(this, "Terminal unavailable.", Toast.LENGTH_SHORT).show();
            }
        });
        settings.setOnClickListener(v -> startActivity(new Intent(this, SettingsActivity.class)));
        update.setOnClickListener(v -> {
            try {
                startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/GoSo-Softweres-Real/goos-website/releases/latest")));
            } catch (Exception e) {
                Toast.makeText(this, "Could not open updates.", Toast.LENGTH_SHORT).show();
            }
        });
        back.setOnClickListener(v -> finish());
    }
}
