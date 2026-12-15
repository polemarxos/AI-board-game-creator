package com.boardgamestudio.app;

import android.content.Context;
import android.net.wifi.WifiManager;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Enumeration;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.LinkedBlockingQueue;
import org.json.JSONObject;

/* Same-Wi-Fi games: UDP discovery ("BGS?<game>" -> "BGS!<port>|<info>") and newline-delimited JSON over TCP.
   Board Game Studio runtime. */
public class Lan {
    static String GAME = "game";       // set from assets/bgs.cfg by MainActivity
    static int UDP_PORT = 42000;
    static int TCP_BASE = 44000;
    final MainActivity act;
    volatile String info = "{}";
    volatile boolean hosting;
    ServerSocket server;
    DatagramSocket udp;
    final Map<Integer, Conn> conns = new ConcurrentHashMap<Integer, Conn>();
    int nextId = 1;
    volatile Conn client;
    WifiManager.MulticastLock mlock;

    Lan(MainActivity a) { act = a; }

    void cb(final String fn, final String... args) {
        StringBuilder sb = new StringBuilder("window.LanCb && LanCb.").append(fn).append(" && LanCb.").append(fn).append("(");
        for (int i = 0; i < args.length; i++) { if (i > 0) sb.append(','); sb.append(args[i]); }
        sb.append(")");
        final String code = sb.toString();
        act.runOnUiThread(new Runnable() { public void run() { act.js(code); } });
    }
    static String q(String s) { return JSONObject.quote(s == null ? "" : s); }

    void lock(boolean on) {
        try {
            if (mlock == null) { WifiManager wm = (WifiManager) act.getApplicationContext().getSystemService(Context.WIFI_SERVICE); mlock = wm.createMulticastLock("bgs"); mlock.setReferenceCounted(false); }
            if (on) mlock.acquire(); else mlock.release();
        } catch (Throwable t) { }
    }

    /* ---------------- host ---------------- */
    synchronized void host(String room, String inf) {
        info = inf;
        if (hosting) return;
        hosting = true;
        lock(true);
        new Thread(new Runnable() { public void run() {
            for (int p = TCP_BASE; p < TCP_BASE + 20 && server == null; p++) {
                try { ServerSocket s = new ServerSocket(); s.setReuseAddress(true); s.bind(new InetSocketAddress(p)); server = s; } catch (Exception e) { }
            }
            if (server == null) { hosting = false; return; }
            startUdpResponder();
            while (hosting) {
                try {
                    Socket so = server.accept();
                    so.setTcpNoDelay(true); so.setKeepAlive(true);
                    final int id;
                    synchronized (Lan.this) { id = nextId++; }
                    final Conn c = new Conn(so);
                    conns.put(id, c);
                    c.start(new Line() {
                        public void line(String s) { cb("onHostMsg", String.valueOf(id), q(s)); }
                        public void closed() { conns.remove(id); cb("onHostConn", String.valueOf(id), "false"); }
                    });
                    cb("onHostConn", String.valueOf(id), "true");
                } catch (Exception e) { if (!hosting) break; }
            }
        } }).start();
    }

    void startUdpResponder() {
        new Thread(new Runnable() { public void run() {
            try {
                DatagramSocket s = new DatagramSocket(null);
                s.setReuseAddress(true); s.setBroadcast(true);
                s.bind(new InetSocketAddress(UDP_PORT));
                udp = s;
                byte[] buf = new byte[2048];
                while (hosting) {
                    DatagramPacket pk = new DatagramPacket(buf, buf.length);
                    s.receive(pk);
                    String m = new String(pk.getData(), 0, pk.getLength(), "UTF-8");
                    if (m.equals("BGS?" + GAME) && server != null) {
                        byte[] out = ("BGS!" + server.getLocalPort() + "|" + info).getBytes("UTF-8");
                        s.send(new DatagramPacket(out, out.length, pk.getAddress(), pk.getPort()));
                    }
                }
            } catch (Exception e) { }
        } }).start();
    }

    void setInfo(String inf) { info = inf; }
    void sendTo(int id, String msg) { Conn c = conns.get(id); if (c != null) c.send(msg); }

    synchronized void stopHost() {
        hosting = false;
        try { if (server != null) server.close(); } catch (Exception e) { }
        try { if (udp != null) udp.close(); } catch (Exception e) { }
        server = null; udp = null;
        for (Conn c : conns.values()) c.close();
        conns.clear();
        lock(false);
    }

    /* ---------------- client ---------------- */
    void discover() {
        lock(true);
        new Thread(new Runnable() { public void run() {
            DatagramSocket s = null;
            try {
                s = new DatagramSocket();
                s.setBroadcast(true); s.setSoTimeout(400);
                byte[] q = ("BGS?" + GAME).getBytes("UTF-8");
                for (InetAddress a : broadcasts()) {
                    try { s.send(new DatagramPacket(q, q.length, a, UDP_PORT)); } catch (Exception e) { }
                }
                long end = System.currentTimeMillis() + 1500;
                byte[] buf = new byte[4096];
                while (System.currentTimeMillis() < end) {
                    try {
                        DatagramPacket pk = new DatagramPacket(buf, buf.length);
                        s.receive(pk);
                        String m = new String(pk.getData(), 0, pk.getLength(), "UTF-8");
                        if (!m.startsWith("BGS!")) continue;
                        int bar = m.indexOf('|');
                        String port = m.substring(4, bar), inf = m.substring(bar + 1);
                        cb("onFound", q(pk.getAddress().getHostAddress()), port, q(inf));
                    } catch (java.net.SocketTimeoutException te) { }
                }
            } catch (Exception e) {
            } finally { if (s != null) s.close(); }
        } }).start();
    }

    List<InetAddress> broadcasts() {
        List<InetAddress> out = new ArrayList<InetAddress>();
        try {
            Enumeration<NetworkInterface> en = NetworkInterface.getNetworkInterfaces();
            for (NetworkInterface ni : Collections.list(en)) {
                if (!ni.isUp() || ni.isLoopback()) continue;
                for (InterfaceAddress ia : ni.getInterfaceAddresses()) { InetAddress b = ia.getBroadcast(); if (b != null) out.add(b); }
            }
        } catch (Exception e) { }
        try { out.add(InetAddress.getByName("255.255.255.255")); } catch (Exception e) { }
        return out;
    }

    void join(final String ip, final int port) {
        leave();
        new Thread(new Runnable() { public void run() {
            try {
                Socket so = new Socket();
                so.connect(new InetSocketAddress(ip, port), 4000);
                so.setTcpNoDelay(true); so.setKeepAlive(true);
                final Conn c = new Conn(so);
                client = c;
                c.start(new Line() {
                    public void line(String s) { cb("onClientMsg", q(s)); }
                    public void closed() { if (client == c) { client = null; cb("onClientState", "false"); } }
                });
                cb("onClientState", "true");
            } catch (Exception e) { cb("onClientState", "false"); }
        } }).start();
    }
    void clientSend(String msg) { Conn c = client; if (c != null) c.send(msg); }
    void leave() { Conn c = client; client = null; if (c != null) c.close(); }
    void stopAll() { leave(); stopHost(); }

    /* ---------------- connection ---------------- */
    interface Line { void line(String s); void closed(); }

    static class Conn {
        final Socket so;
        final LinkedBlockingQueue<String> out = new LinkedBlockingQueue<String>();
        volatile boolean open = true;
        Conn(Socket s) { so = s; }
        void start(final Line l) {
            new Thread(new Runnable() { public void run() {
                try {
                    BufferedReader r = new BufferedReader(new InputStreamReader(so.getInputStream(), "UTF-8"));
                    String s;
                    while (open && (s = r.readLine()) != null) if (s.length() > 0) l.line(s);
                } catch (Exception e) { }
                close(); l.closed();
            } }).start();
            new Thread(new Runnable() { public void run() {
                try {
                    OutputStream o = so.getOutputStream();
                    while (open) {
                        String m = out.take();
                        if (!open) break;
                        o.write((m.replace("\n", " ") + "\n").getBytes("UTF-8"));
                        o.flush();
                    }
                } catch (Exception e) { }
                close();
            } }).start();
        }
        void send(String m) { if (open) out.offer(m); }
        void close() { if (!open) return; open = false; out.offer(""); try { so.close(); } catch (Exception e) { } }
    }
}
