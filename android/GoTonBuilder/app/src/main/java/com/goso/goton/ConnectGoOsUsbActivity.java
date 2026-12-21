package com.goso.goton;

import android.content.Intent;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.storage.StorageManager;
import android.os.storage.StorageVolume;
import android.provider.Settings;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import androidx.appcompat.app.AppCompatActivity;

import java.io.File;
import java.util.ArrayList;
import java.util.List;

/**
 * Connect to a GoSo Gaming Console USB stick (the portable, non-bootable GoOS USB).
 * Detects attached storage volumes and USB devices, finds the GoOS USB by its marker files
 * (GoOS.exe / README-GoOS.txt / GOOS_CONSOLE / tracker/tracker.html), lists games and apps on it,
 * and opens the GoOS Desktop connected to that USB root.
 */
public class ConnectGoOsUsbActivity extends AppCompatActivity {

    private TextView usbStatus;
    private LinearLayout usbList;
    private final List<File> goosVolumes = new ArrayList<>();

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_connect_usb);

        usbStatus = findViewById(R.id.usbStatus);
        usbList = findViewById(R.id.usbList);
        Button rescan = findViewById(R.id.usbRescan);
        Button grant = findViewById(R.id.usbGrantAccess);
        Button open = findViewById(R.id.usbOpenDesktop);
        Button back = findViewById(R.id.usbBack);

        rescan.setOnClickListener(v -> scanUsb());
        grant.setOnClickListener(v -> requestAllFilesAccess());
        open.setOnClickListener(v -> {
            if (goosVolumes.isEmpty()) {
                Toast.makeText(this, "No GoSo USB detected yet. Plug in the GoSo Gaming Console USB and tap Rescan.", Toast.LENGTH_LONG).show();
            } else {
                connectTo(goosVolumes.get(0));
            }
        });
        back.setOnClickListener(v -> finish());

        scanUsb();
    }

    @Override
    protected void onResume() {
        super.onResume();
        scanUsb();
    }

    private void requestAllFilesAccess() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && !Environment.isExternalStorageManager()) {
            try {
                Intent i = new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION,
                        Uri.parse("package:" + getPackageName()));
                startActivity(i);
            } catch (Exception e) {
                try {
                    startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION));
                } catch (Exception e2) {
                    Toast.makeText(this, "Could not open storage permission screen.", Toast.LENGTH_SHORT).show();
                }
            }
        } else {
            Toast.makeText(this, "Storage access already granted.", Toast.LENGTH_SHORT).show();
        }
    }

    private void scanUsb() {
        goosVolumes.clear();
        usbList.removeAllViews();
        StringBuilder report = new StringBuilder();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && !Environment.isExternalStorageManager()) {
            report.append("Tip: tap 'Grant Files Access' so Android lets GoOS read the USB drive.\n");
        }

        List<File> candidates = new ArrayList<>();
        try {
            StorageManager sm = (StorageManager) getSystemService(STORAGE_SERVICE);
            if (sm != null) {
                for (StorageVolume v : sm.getStorageVolumes()) {
                    String label = "";
                    try { label = v.getDescription(this); } catch (Exception ignored) { }
                    File dir = null;
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                        try { dir = v.getDirectory(); } catch (Exception ignored) { }
                    }
                    if (dir == null) {
                        String uuid = v.getUuid();
                        if (uuid != null) {
                            File a = new File("/storage/" + uuid);
                            File b = new File("/mnt/media_rw/" + uuid);
                            if (a.exists()) dir = a; else if (b.exists()) dir = b;
                        }
                    }
                    if (dir != null && dir.exists()) {
                        candidates.add(dir);
                        addVolumeRow(dir, label);
                    }
                }
            }
        } catch (Exception e) {
            report.append("Storage scan warning: ").append(e.getMessage()).append("\n");
        }

        File primary = Environment.getExternalStorageDirectory();
        if (primary != null && primary.exists() && !candidates.contains(primary)) {
            candidates.add(primary);
            addVolumeRow(primary, "Internal storage");
        }

        // attached USB devices (OTG)
        try {
            UsbManager um = (UsbManager) getSystemService(USB_SERVICE);
            if (um != null) {
                for (UsbDevice d : um.getDeviceList().values()) {
                    report.append("USB device: ").append(d.getDeviceName())
                            .append("  (").append(d.getVendorId()).append(":").append(d.getProductId()).append(")\n");
                }
            }
        } catch (Exception ignored) { }

        if (goosVolumes.isEmpty()) {
            report.insert(0, "No GoSo Gaming Console USB found yet.\nPlug the GoOS USB stick into this device with a USB-OTG adapter, then tap Rescan.\n\n");
        } else {
            report.insert(0, "GoSo Gaming Console USB connected: " + goosVolumes.get(0).getAbsolutePath() + "\n\n");
        }
        usbStatus.setText(report.toString());
    }

    private void addVolumeRow(File dir, String label) {
        boolean goos = looksLikeGoOs(dir);
        int markers = countMarkers(dir);
        int games = countFiles(new File(dir, "games"), ".html");
        if (goos) goosVolumes.add(dir);

        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.VERTICAL);
        row.setPadding(0, 10, 0, 10);

        TextView title = new TextView(this);
        title.setText((goos ? "✔ GoSo Gaming Console USB" : "Storage volume") + (label == null || label.isEmpty() ? "" : "  -  " + label));
        title.setTextColor(goos ? 0xFF67E8F9 : 0xFFEEF2FF);
        title.setTextSize(16);
        row.addView(title);

        TextView detail = new TextView(this);
        detail.setText(dir.getAbsolutePath() + "\nGoOS markers: " + markers + "  -  games found: " + games + "  -  readable: " + dir.canRead());
        detail.setTextColor(0xFFB4C0F0);
        detail.setTextSize(13);
        row.addView(detail);

        Button open = new Button(this);
        open.setText(goos ? "Connect & Open GoOS Desktop" : "Open this volume");
        open.setOnClickListener(v -> connectTo(dir));
        row.addView(open);

        usbList.addView(row);
    }

    private boolean looksLikeGoOs(File root) {
        return new File(root, "GoOS.exe").exists()
                || new File(root, "README-GoOS.txt").exists()
                || new File(root, "GOOS_CONSOLE").exists()
                || new File(root, "tracker/tracker.html").exists()
                || (new File(root, "GoOS-Watch.exe").exists() && new File(root, "games").exists());
    }

    private int countMarkers(File root) {
        String[] names = {"GoOS.exe", "GoOS-Watch.exe", "README-GoOS.txt", "GOOS_CONSOLE", "START-GOOS.bat", "tracker/tracker.html", "games", "data"};
        int n = 0;
        for (String name : names) {
            File f = new File(root, name);
            if (f.exists()) n++;
        }
        return n;
    }

    private int countFiles(File dir, String ext) {
        if (dir == null || !dir.isDirectory() || !dir.canRead()) return 0;
        File[] files = dir.listFiles();
        if (files == null) return 0;
        int n = 0;
        for (File f : files) {
            if (f.isFile() && f.getName().toLowerCase().endsWith(ext)) n++;
        }
        return n;
    }

    private void connectTo(File root) {
        Intent i = new Intent(this, GoOSDesktopActivity.class);
        i.putExtra("usb_root", root.getAbsolutePath());
        i.putExtra("usb_name", looksLikeGoOs(root) ? "GoSo Gaming Console USB" : root.getName());
        startActivity(i);
    }
}
