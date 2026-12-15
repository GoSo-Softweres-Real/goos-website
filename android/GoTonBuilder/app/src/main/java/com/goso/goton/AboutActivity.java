package com.goso.goton;

import android.os.Bundle;
import android.widget.Button;
import android.widget.TextView;

import androidx.appcompat.app.AppCompatActivity;

public class AboutActivity extends AppCompatActivity {

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_about);

        TextView body = findViewById(R.id.aboutBody);
        body.setText(
                "GoDroid (GoOS by GoSo Softwares)\n\n" +
                "GoTon is a Proton-style compatibility layer by GoSo Softwares, inspired by Valve's Proton 11.0.3 architecture. " +
                "This Android app is the GoTon runtime manager/launcher for Android 12â€“16 (arm64).\n\n" +
                "Core stack (runtime bundle):\n" +
                "â€¢ Wine (Windows API compatibility)\n" +
                "â€¢ Box64/FEX (x86_64 emulation on arm64 Android)\n" +
                "â€¢ DXVK (Direct3D 9/10/11 over Vulkan)\n" +
                "â€¢ VKD3D-Proton (Direct3D 12 over Vulkan)\n" +
                "â€¢ Esync/Fsync scheduling optimizations\n\n" +
                "How it works:\n" +
                "1. Build this APK with Docker or Gradle.\n" +
                "2. Import a GoTon runtime bundle to your device.\n" +
                "3. Add a Windows game (.exe) and configure settings.\n" +
                "4. Launch through the GoTon runtime.\n\n" +
                "This project is part of the GoOS ecosystem (GoSo Softwares).\n" +
                "License: GoTon app shell MIT; bundled third-party components keep upstream licenses."
        );

        Button back = findViewById(R.id.btnBackAbout);
        back.setOnClickListener(v -> finish());
    }
}

