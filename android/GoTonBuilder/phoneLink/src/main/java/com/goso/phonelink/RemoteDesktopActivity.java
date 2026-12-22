package com.goso.phonelink;

import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.MotionEvent;
import android.view.View;
import android.widget.Button;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import androidx.appcompat.app.AppCompatActivity;

import com.google.android.material.button.MaterialButton;

import org.json.JSONObject;

import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;

public class RemoteDesktopActivity extends AppCompatActivity {
    private ImageView imageView;
    private TextView status;
    private View keyScroll;
    private LinearLayout keyRow;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private ScheduledExecutorService poller;
    private final AtomicBoolean running = new AtomicBoolean(false);
    private final AtomicBoolean fetching = new AtomicBoolean(false);
    private volatile int frameW = 0, frameH = 0;
    private String base = "", token = "";
    private long lastMoveSent = 0;
    private float downX, downY;
    private long downTime;
    private boolean dragged = false;
    private long lastTapTime = 0;
    private float lastTapX, lastTapY;
    private int frames = 0;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_remote_desktop);
        imageView = findViewById(R.id.rdImage);
        status = findViewById(R.id.rdStatus);
        keyScroll = findViewById(R.id.rdKeyScroll);
        keyRow = findViewById(R.id.rdKeyRow);
        base = GoOsHttp.base(PhonePrefs.host(this), PhonePrefs.port(this));
        token = PhonePrefs.token(this);

        MaterialButton close = findViewById(R.id.rdClose);
        close.setOnClickListener(v -> finish());
        MaterialButton rightClick = findViewById(R.id.rdRightClick);
        rightClick.setOnClickListener(v -> sendInputAsync(new JSONObject(), "rightclick"));
        MaterialButton scrollUp = findViewById(R.id.rdScrollUp);
        scrollUp.setOnClickListener(v -> sendScroll(120));
        MaterialButton scrollDown = findViewById(R.id.rdScrollDown);
        scrollDown.setOnClickListener(v -> sendScroll(-120));
        MaterialButton keys = findViewById(R.id.rdKeys);
        keys.setOnClickListener(v -> keyScroll.setVisibility(keyScroll.getVisibility() == View.VISIBLE ? View.GONE : View.VISIBLE));

        buildKeyButtons();
        imageView.setOnTouchListener(this::onScreenTouch);
        if (token.isEmpty()) {
            status.setText("Not paired. Close this screen and pair from GoOS Phone Link first.");
        }
    }

    private void buildKeyButtons() {
        String[][] keys = {
                {"Esc", "esc"}, {"Tab", "tab"}, {"Enter", "enter"}, {"⌫", "backspace"}, {"Del", "delete"},
                {"Space", "space"}, {"Win", "win"}, {"Alt", "alt"}, {"←", "left"}, {"↑", "up"}, {"→", "right"}, {"↓", "down"}
        };
        float d = getResources().getDisplayMetrics().density;
        for (String[] k : keys) {
            Button b = new Button(this);
            b.setText(k[0]);
            b.setAllCaps(false);
            b.setTextSize(12);
            b.setPadding((int) (10 * d), 0, (int) (10 * d), 0);
            b.setMinimumWidth(0);
            b.setMinimumHeight(0);
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.WRAP_CONTENT, (int) (44 * d));
            lp.setMargins((int) (3 * d), 0, (int) (3 * d), 0);
            b.setLayoutParams(lp);
            String key = k[1];
            b.setOnClickListener(v -> {
                try {
                    JSONObject o = new JSONObject();
                    o.put("type", "key");
                    o.put("key", key);
                    sendInputAsync(o, null);
                } catch (Throwable ignored) {}
            });
            keyRow.addView(b);
        }
    }

    @Override
    protected void onStart() {
        super.onStart();
        if (token.isEmpty()) return;
        running.set(true);
        frames = 0;
        poller = Executors.newSingleThreadScheduledExecutor();
        poller.scheduleWithFixedDelay(this::fetchFrame, 0, 300, TimeUnit.MILLISECONDS);
    }

    @Override
    protected void onStop() {
        running.set(false);
        if (poller != null) {
            try { poller.shutdownNow(); } catch (Throwable ignored) {}
            poller = null;
        }
        super.onStop();
    }

    private void fetchFrame() {
        if (!running.get() || !fetching.compareAndSet(false, true)) return;
        try {
            byte[] jpeg = GoOsHttp.getBytes(base + "/remote/frame?token=" + GoOsHttp.enc(token), 4000);
            Bitmap bmp = BitmapFactory.decodeByteArray(jpeg, 0, jpeg.length);
            if (bmp != null) {
                frameW = bmp.getWidth();
                frameH = bmp.getHeight();
                int f = ++frames;
                ui.post(() -> {
                    imageView.setImageBitmap(bmp);
                    status.setText("● Remote Desktop — " + frameW + "×" + frameH + " • frame " + f + " • tap = click, hold = right-click, drag = move");
                });
            }
        } catch (Throwable t) {
            ui.post(() -> status.setText("Connection issue: " + t.getMessage() + " — retrying..."));
        } finally {
            fetching.set(false);
        }
    }

    private void sendScroll(int delta) {
        try {
            JSONObject o = new JSONObject();
            o.put("type", "scroll");
            o.put("delta", delta);
            sendInputAsync(o, null);
        } catch (Throwable ignored) {}
    }

    private void sendInputAsync(JSONObject baseObj, String typeOverride) {
        if (token.isEmpty()) return;
        new Thread(() -> {
            try {
                JSONObject o = new JSONObject(baseObj.toString());
                if (typeOverride != null) o.put("type", typeOverride);
                GoOsHttp.postJson(base + "/remote/input?token=" + GoOsHttp.enc(token), o, 4000);
            } catch (Throwable ignored) {}
        }).start();
    }

    private float[] normalize(float vx, float vy) {
        int vw = imageView.getWidth(), vh = imageView.getHeight();
        if (vw <= 0 || vh <= 0 || frameW <= 0 || frameH <= 0) return new float[]{-1, -1};
        float scale = Math.min(vw / (float) frameW, vh / (float) frameH);
        float dw = frameW * scale, dh = frameH * scale;
        float offX = (vw - dw) / 2f, offY = (vh - dh) / 2f;
        float nx = (vx - offX) / dw;
        float ny = (vy - offY) / dh;
        nx = Math.max(0f, Math.min(1f, nx));
        ny = Math.max(0f, Math.min(1f, ny));
        return new float[]{nx, ny};
    }

    private boolean onScreenTouch(View v, MotionEvent e) {
        float d = getResources().getDisplayMetrics().density;
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                downX = e.getX(); downY = e.getY(); downTime = System.currentTimeMillis();
                dragged = false;
                return true;
            case MotionEvent.ACTION_MOVE: {
                float dx = e.getX() - downX, dy = e.getY() - downY;
                if (dx * dx + dy * dy > (12 * d) * (12 * d)) dragged = true;
                long now = System.currentTimeMillis();
                if (dragged && now - lastMoveSent > 45) {
                    lastMoveSent = now;
                    float[] p = normalize(e.getX(), e.getY());
                    if (p[0] >= 0) {
                        try {
                            JSONObject o = new JSONObject();
                            o.put("type", "move");
                            o.put("x", p[0]);
                            o.put("y", p[1]);
                            sendInputAsync(o, null);
                        } catch (Throwable ignored) {}
                    }
                }
                return true;
            }
            case MotionEvent.ACTION_UP: {
                long dur = System.currentTimeMillis() - downTime;
                float dx = e.getX() - downX, dy = e.getY() - downY;
                if (dx * dx + dy * dy < (18 * d) * (18 * d)) {
                    float[] p = normalize(e.getX(), e.getY());
                    if (p[0] >= 0) {
                        try {
                            long now = System.currentTimeMillis();
                            boolean dbl = (now - lastTapTime < 320) &&
                                    Math.abs(e.getX() - lastTapX) < 48 * d &&
                                    Math.abs(e.getY() - lastTapY) < 48 * d;
                            lastTapTime = dbl ? 0 : now;
                            lastTapX = e.getX(); lastTapY = e.getY();
                            JSONObject o = new JSONObject();
                            o.put("x", p[0]);
                            o.put("y", p[1]);
                            if (dur > 550 && !dbl) {
                                o.put("type", "rightclick");
                            } else if (dbl) {
                                o.put("type", "dblclick");
                            } else {
                                o.put("type", "click");
                            }
                            sendInputAsync(o, null);
                        } catch (Throwable ignored) {}
                    }
                }
                return true;
            }
        }
        return false;
    }
}
