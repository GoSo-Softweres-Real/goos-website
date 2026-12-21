package com.goso.gooswatch

import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : AppCompatActivity() {
    private val handler = Handler(Looper.getMainLooper())
    private val tick = object : Runnable {
        override fun run() {
            val now = Date()
            findViewById<TextView>(R.id.timeText).text = SimpleDateFormat("HH:mm", Locale.getDefault()).format(now)
            findViewById<TextView>(R.id.secondsText).text = SimpleDateFormat("ss", Locale.getDefault()).format(now)
            findViewById<TextView>(R.id.dateText).text = SimpleDateFormat("EEE, MMM d", Locale.getDefault()).format(now)
            findViewById<TextView>(R.id.batteryText).text = "GoOS Smart Watch"
            handler.postDelayed(this, 1000)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
    }

    override fun onResume() { super.onResume(); handler.post(tick) }
    override fun onPause() { super.onPause(); handler.removeCallbacks(tick) }
}
