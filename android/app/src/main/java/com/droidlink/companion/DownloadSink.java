package com.droidlink.companion;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;

/**
 * 下载落盘策略。
 * Android 10+ 走 MediaStore，文件出现在系统「下载/DroidLink」里；
 * 更低版本写公共下载目录（需要存储权限）。
 */
public interface DownloadSink {

    /** 给用户看的保存位置。 */
    String displayPath();

    OutputStream open() throws IOException;

    void commit(long bytes) throws IOException;

    void abort();

    static DownloadSink create(Context context, String fileName) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            return new MediaStoreSink(context, fileName);
        }
        return new PublicFileSink(fileName);
    }

    /** Android 10+：先标记 IS_PENDING，完成后转正，失败删除条目。 */
    final class MediaStoreSink implements DownloadSink {
        private final ContentResolver resolver;
        private final String fileName;
        private final ContentValues values = new ContentValues();
        private Uri uri;

        MediaStoreSink(Context context, String fileName) {
            this.resolver = context.getContentResolver();
            this.fileName = fileName;
        }

        @Override
        public String displayPath() {
            return "下载/DroidLink/" + fileName;
        }

        @Override
        public OutputStream open() throws IOException {
            values.clear();
            values.put(MediaStore.Downloads.DISPLAY_NAME, fileName);
            values.put(MediaStore.Downloads.MIME_TYPE, "application/octet-stream");
            values.put(MediaStore.Downloads.RELATIVE_PATH,
                    Environment.DIRECTORY_DOWNLOADS + "/DroidLink");
            values.put(MediaStore.Downloads.IS_PENDING, 1);

            uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
            if (uri == null) {
                throw new IOException("无法在“下载”目录创建文件");
            }

            OutputStream stream = resolver.openOutputStream(uri);
            if (stream == null) {
                throw new IOException("无法写入“下载”目录");
            }
            return stream;
        }

        @Override
        public void commit(long bytes) {
            ContentValues done = new ContentValues();
            done.put(MediaStore.Downloads.IS_PENDING, 0);
            resolver.update(uri, done, null, null);
        }

        @Override
        public void abort() {
            if (uri != null) {
                resolver.delete(uri, null, null);
                uri = null;
            }
        }
    }

    /** Android 9 及以下：写公共目录，先 .part 再改名。 */
    final class PublicFileSink implements DownloadSink {
        private final String fileName;
        private File target;
        private File temp;

        PublicFileSink(String fileName) {
            this.fileName = fileName;
        }

        @Override
        public String displayPath() {
            return "下载/DroidLink/" + fileName;
        }

        @Override
        public OutputStream open() throws IOException {
            File dir = new File(
                    Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS),
                    "DroidLink");

            if (!dir.exists() && !dir.mkdirs()) {
                throw new IOException("无法创建下载目录");
            }

            target = new File(dir, fileName);
            temp = new File(dir, fileName + ".part");
            return new FileOutputStream(temp);
        }

        @Override
        public void commit(long bytes) throws IOException {
            if (target.exists() && !target.delete()) {
                throw new IOException("无法覆盖同名文件");
            }
            if (!temp.renameTo(target)) {
                throw new IOException("无法重命名临时文件");
            }
        }

        @Override
        public void abort() {
            if (temp != null) {
                //noinspection ResultOfMethodCallIgnored
                temp.delete();
            }
        }
    }
}
