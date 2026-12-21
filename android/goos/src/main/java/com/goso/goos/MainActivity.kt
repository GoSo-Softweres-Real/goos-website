package com.goso.goos

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import com.google.android.material.button.MaterialButton
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : AppCompatActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        findViewById<TextView>(R.id.clockText).text = SimpleDateFormat("HH:mm", Locale.getDefault()).format(Date())
        findViewById<TextView>(R.id.dateText).text = SimpleDateFormat("EEE, MMM d", Locale.getDefault()).format(Date())

        fun openUrl(url: String) = startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)))
        fun msg(name: String) = Toast.makeText(this, "$name coming soon in GoOS Android", Toast.LENGTH_SHORT).show()

        findViewById<MaterialButton>(R.id.btnStore).setOnClickListener { openUrl("https://goso-softweres-real.github.io/goos-website/#download") }
        findViewById<MaterialButton>(R.id.btnGames).setOnClickListener { msg("Games") }
        findViewById<MaterialButton>(R.id.btnYouTube).setOnClickListener { openUrl("https://m.youtube.com") }
        findViewById<MaterialButton>(R.id.btnChatGPT).setOnClickListener { openUrl("https://chatgpt.com") }
        findViewById<MaterialButton>(R.id.btnSettings).setOnClickListener { msg("Settings") }
        findViewById<MaterialButton>(R.id.btnStripe).setOnClickListener { openUrl("https://buy.stripe.com/test_28E8wOewJ7MQdHO7Z58bS00") }
        findViewById<MaterialButton>(R.id.btnWebsite).setOnClickListener { openUrl("https://goso-softweres-real.github.io/goos-website/") }
        findViewById<MaterialButton>(R.id.btnPlayForge).setOnClickListener { openUrl("https://goso-softweres-real.github.io/PlayForge/") }
    }
}
