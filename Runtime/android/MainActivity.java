package com.boardgamestudio.app;

import android.Manifest;
import android.app.Activity;
import android.content.Context;
import android.content.pm.PackageManager;
import android.content.res.AssetManager;
import android.graphics.Color;
import android.media.AudioManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Vibrator;
import android.view.View;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.PermissionRequest;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import java.io.InputStream;
import java.lang.reflect.Method;
import java.util.HashMap;
import java.util.Map;

/* Board Game Studio runtime (the same compiled code for every game; per-game values come from assets/bgs.cfg). Serves www/ from the APK assets at https://appassets.androidplatform.net/
   (a secure context, so the microphone works) and exposes AndroidBridge for Wi-Fi games and voice. */
public class MainActivity extends Activity {
    static final String HOST = "appassets.androidplatform.net";
    WebView web;
    Lan lan;
    PermissionRequest pendingPerm;
    FrameLayout root;

    static final java.util.Properties CFG = new java.util.Properties();

    void loadConfig() {
        try { InputStream in = getAssets().open("bgs.cfg"); CFG.load(new java.io.InputStreamReader(in, "UTF-8")); in.close(); } catch (Throwable t) { }
        Lan.GAME = cfg("game", "game");
        try { Lan.UDP_PORT = Integer.parseInt(cfg("udp", "42000")); } catch (Throwable t) { }
        try { Lan.TCP_BASE = Integer.parseInt(cfg("tcp", "44000")); } catch (Throwable t) { }
    }

    static String cfg(String k, String d) { String v = CFG.getProperty(k); return v == null || v.length() == 0 ? d : v; }

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        Window w = getWindow();
        w.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        if (Build.VERSION.SDK_INT >= 28) {
            try {
                WindowManager.LayoutParams lp = w.getAttributes();
                lp.getClass().getField("layoutInDisplayCutoutMode").setInt(lp, 1); // SHORT_EDGES
                w.setAttributes(lp);
            } catch (Throwable t) { }
        }
        loadConfig();
        root = new FrameLayout(this);
        int bg = 0xff20263a;
        try { bg = Color.parseColor(cfg("bg", "#20263a")); } catch (Throwable t) { }
        root.setBackgroundColor(bg);
        web = new WebView(this);
        root.addView(web, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false);
        s.setAllowFileAccess(false);
        s.setTextZoom(100);
        lan = new Lan(this);
        web.addJavascriptInterface(new Bridge(), "AndroidBridge");
        web.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) { return serve(r.getUrl()); }
            @SuppressWarnings("deprecation")
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView v, String url) { return serve(Uri.parse(url)); }
            @Override
            public boolean shouldOverrideUrlLoading(WebView v, String url) { return !url.startsWith("https://" + HOST + "/"); }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override
            public void onPermissionRequest(final PermissionRequest req) {
                runOnUiThread(new Runnable() { public void run() {
                    if (Build.VERSION.SDK_INT >= 23 && checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                        pendingPerm = req;
                        requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 7);
                    } else req.grant(req.getResources());
                } });
            }
        });
        root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            public WindowInsets onApplyWindowInsets(View v, WindowInsets in) { sendInsets(in); return in; }
        });
        hideBars();
        web.loadUrl("https://" + HOST + "/www/index.html");
    }

    WebResourceResponse serve(Uri u) {
        if (u == null || !HOST.equals(u.getHost())) return null;
        String p = u.getPath();
        if (p == null || p.equals("/")) p = "/www/index.html";
        try {
            AssetManager am = getAssets();
            InputStream in = am.open(p.substring(1));
            WebResourceResponse r = new WebResourceResponse(mime(p), mime(p).startsWith("text") || p.endsWith(".js") || p.endsWith(".json") ? "utf-8" : null, in);
            if (Build.VERSION.SDK_INT >= 21) {
                Map<String, String> hd = new HashMap<String, String>();
                hd.put("Cache-Control", "no-cache");
                hd.put("Access-Control-Allow-Origin", "*");
                r.setResponseHeaders(hd);
            }
            return r;
        } catch (Exception e) {
            return new WebResourceResponse("text/plain", "utf-8", 404, "Not found", null, null);
        }
    }

    static String mime(String p) {
        String l = p.toLowerCase();
        if (l.endsWith(".html")) return "text/html";
        if (l.endsWith(".js")) return "application/javascript";
        if (l.endsWith(".css")) return "text/css";
        if (l.endsWith(".json")) return "application/json";
        if (l.endsWith(".png")) return "image/png";
        if (l.endsWith(".jpg") || l.endsWith(".jpeg")) return "image/jpeg";
        if (l.endsWith(".webp")) return "image/webp";
        if (l.endsWith(".svg")) return "image/svg+xml";
        if (l.endsWith(".gif")) return "image/gif";
        if (l.endsWith(".mp3")) return "audio/mpeg";
        if (l.endsWith(".ogg")) return "audio/ogg";
        if (l.endsWith(".wav")) return "audio/wav";
        if (l.endsWith(".woff2")) return "font/woff2";
        if (l.endsWith(".ttf")) return "font/ttf";
        if (l.endsWith(".pdf")) return "application/pdf";
        return "application/octet-stream";
    }

    void sendInsets(WindowInsets in) {
        int top = 0, bottom = 0;
        if (Build.VERSION.SDK_INT >= 28) {
            try {
                Object dc = in.getClass().getMethod("getDisplayCutout").invoke(in);
                if (dc != null) {
                    top = (Integer) dc.getClass().getMethod("getSafeInsetTop").invoke(dc);
                    bottom = (Integer) dc.getClass().getMethod("getSafeInsetBottom").invoke(dc);
                }
            } catch (Throwable t) { }
        }
        float d = getResources().getDisplayMetrics().density;
        final String js = "document.documentElement.style.setProperty('--st','" + Math.round(top / d) + "px');document.documentElement.style.setProperty('--sb','" + Math.round(bottom / d) + "px');";
        web.post(new Runnable() { public void run() { js(js); } });
    }

    @SuppressWarnings("deprecation")
    void hideBars() {
        View d = getWindow().getDecorView();
        d.setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                | View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
        if (Build.VERSION.SDK_INT >= 30) {
            try {
                Window w = getWindow();
                w.getClass().getMethod("setDecorFitsSystemWindows", boolean.class).invoke(w, false);
                Object c = w.getClass().getMethod("getInsetsController").invoke(w);
                if (c != null) {
                    Class<?> T = Class.forName("android.view.WindowInsets$Type");
                    int bars = (Integer) T.getMethod("systemBars").invoke(null);
                    c.getClass().getMethod("hide", int.class).invoke(c, bars);
                    c.getClass().getMethod("setSystemBarsBehavior", int.class).invoke(c, 2); // show transient bars by swipe
                }
            } catch (Throwable t) { }
        }
    }

    void js(String code) { try { web.evaluateJavascript(code, null); } catch (Throwable t) { } }

    @Override
    public void onWindowFocusChanged(boolean f) { super.onWindowFocusChanged(f); if (f) hideBars(); }

    @Override
    protected void onResume() { super.onResume(); hideBars(); }

    @Override
    public void onRequestPermissionsResult(int code, String[] perms, int[] res) {
        if (code == 7 && pendingPerm != null) {
            if (res.length > 0 && res[0] == PackageManager.PERMISSION_GRANTED) pendingPerm.grant(pendingPerm.getResources());
            else pendingPerm.deny();
            pendingPerm = null;
        }
    }

    @Override
    public void onBackPressed() {
        web.evaluateJavascript("(window.onBack && window.onBack()) ? '1' : '0'", new ValueCallback<String>() {
            public void onReceiveValue(String v) { if (v == null || !v.contains("1")) moveTaskToBack(true); }
        });
    }

    @Override
    protected void onDestroy() { lan.stopAll(); super.onDestroy(); }

    class Bridge {
        @JavascriptInterface public void lanHost(String room, String info) { lan.host(room, info); }
        @JavascriptInterface public void lanInfo(String info) { lan.setInfo(info); }
        @JavascriptInterface public void lanSend(int conn, String msg) { lan.sendTo(conn, msg); }
        @JavascriptInterface public void lanStop() { lan.stopHost(); }
        @JavascriptInterface public void lanDiscover() { lan.discover(); }
        @JavascriptInterface public void lanJoin(String ip, int port) { lan.join(ip, port); }
        @JavascriptInterface public void lanClientSend(String msg) { lan.clientSend(msg); }
        @JavascriptInterface public void lanLeave() { lan.leave(); }
        @JavascriptInterface public void vibrate(int ms) { try { ((Vibrator) getSystemService(Context.VIBRATOR_SERVICE)).vibrate(ms); } catch (Throwable t) { } }
        // ---- app updates (from the game maker's GitHub releases or own server) ----
        @JavascriptInterface public String cfgValue(String k) { return cfg(k, ""); }
        @JavascriptInterface public int appVersion() {
            try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionCode; } catch (Throwable t) { return 0; }
        }
        @JavascriptInterface public void openUrl(final String url) {
            runOnUiThread(new Runnable() { public void run() {
                try { startActivity(new android.content.Intent(android.content.Intent.ACTION_VIEW, Uri.parse(url))); } catch (Throwable t) { }
            } });
        }
        /* GET without the browser's cross-site limits; answers window.BGS_HTTP(id, status, body) */
        @JavascriptInterface public void httpGet(final String url, final String id) {
            new Thread(new Runnable() { public void run() {
                int status = 0; String body = "";
                try {
                    java.net.HttpURLConnection c = (java.net.HttpURLConnection) new java.net.URL(url).openConnection();
                    c.setConnectTimeout(10000); c.setReadTimeout(15000);
                    c.setRequestProperty("User-Agent", "BoardGameStudio-app");
                    c.setRequestProperty("Accept", "application/json");
                    status = c.getResponseCode();
                    InputStream in = status < 400 ? c.getInputStream() : c.getErrorStream();
                    if (in != null) {
                        java.io.ByteArrayOutputStream bo = new java.io.ByteArrayOutputStream(); byte[] buf = new byte[8192]; int n;
                        while ((n = in.read(buf)) > 0 && bo.size() < 2000000) bo.write(buf, 0, n);
                        in.close(); body = bo.toString("UTF-8");
                    }
                } catch (Throwable t) { body = String.valueOf(t.getMessage()); }
                final String code = "window.BGS_HTTP&&BGS_HTTP(" + org.json.JSONObject.quote(id) + "," + status + "," + org.json.JSONObject.quote(body) + ")";
                runOnUiThread(new Runnable() { public void run() { js(code); } });
            } }).start();
        }
        @JavascriptInterface public void voiceOn(boolean on) {
            try {
                AudioManager am = (AudioManager) getSystemService(Context.AUDIO_SERVICE);
                am.setMode(on ? AudioManager.MODE_IN_COMMUNICATION : AudioManager.MODE_NORMAL);
                am.setSpeakerphoneOn(on);
            } catch (Throwable t) { }
        }
    }
}
