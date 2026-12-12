package com.droidlink.companion;

/** 一台通过 UDP 广播发现的电脑。 */
public final class Peer {
    public final String name;
    public final String host;
    public final int port;
    public final boolean paired;

    public Peer(String name, String host, int port, boolean paired) {
        this.name = name;
        this.host = host;
        this.port = port;
        this.paired = paired;
    }

    public String key() {
        return host + ":" + port;
    }
}
