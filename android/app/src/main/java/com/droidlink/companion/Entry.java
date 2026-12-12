package com.droidlink.companion;

/** 电脑端目录里的一项。 */
public final class Entry {
    public final String name;
    public final boolean directory;
    public final long size;
    public final String modifiedAt;

    public Entry(String name, boolean directory, long size, String modifiedAt) {
        this.name = name;
        this.directory = directory;
        this.size = size;
        this.modifiedAt = modifiedAt;
    }
}
