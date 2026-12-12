package com.droidlink.companion;

import android.Manifest;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.os.Bundle;
import android.view.Gravity;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.TextView;

import androidx.activity.ComponentActivity;
import androidx.camera.core.CameraSelector;
import androidx.camera.core.CameraState;
import androidx.camera.core.ImageAnalysis;
import androidx.camera.core.ImageProxy;
import androidx.camera.core.Preview;
import androidx.camera.lifecycle.ProcessCameraProvider;
import androidx.camera.view.PreviewView;

import com.google.common.util.concurrent.ListenableFuture;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.ReaderException;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;

import java.nio.ByteBuffer;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** CameraX owns the preview lifecycle. Decode only the luminance plane, locally. */
public final class ScanActivity extends ComponentActivity {
    static final String RESULT = "qr";
    static final int FAILED = RESULT_FIRST_USER;
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final QRCodeReader reader = new QRCodeReader();
    private volatile boolean finished;
    private byte[] luminance;
    private ImageAnalysis analysis;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        DiagnosticLog.event("扫码页启动");
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            fail("相机权限未授权", null);
            return;
        }
        try {
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            FrameLayout frame = new FrameLayout(this);
            PreviewView view = new PreviewView(this);
            view.setImplementationMode(PreviewView.ImplementationMode.COMPATIBLE);
            view.setScaleType(PreviewView.ScaleType.FIT_CENTER);
            frame.addView(view);
            TextView hint = new TextView(this);
            hint.setText("将电脑上的 DroidLink 二维码放在画面中央");
            hint.setTextSize(16);
            hint.setGravity(Gravity.CENTER);
            hint.setTextColor(Color.WHITE);
            hint.setBackgroundColor(0xAA000000);
            hint.setPadding(20, 48, 20, 48);
            frame.addView(hint, new FrameLayout.LayoutParams(-1, -2, Gravity.TOP));
            Button back = new Button(this);
            back.setText("返回");
            back.setOnClickListener(v -> finish());
            frame.addView(back, new FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT,
                    FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM));
            setContentView(frame);
            ListenableFuture<ProcessCameraProvider> future = ProcessCameraProvider.getInstance(this);
            future.addListener(() -> bind(future, view), getMainExecutorCompat());
        } catch (RuntimeException | LinkageError ex) {
            fail("相机初始化失败", ex);
        }
    }

    private java.util.concurrent.Executor getMainExecutorCompat() {
        return androidx.core.content.ContextCompat.getMainExecutor(this);
    }

    private void bind(ListenableFuture<ProcessCameraProvider> future, PreviewView view) {
        if (finished || isFinishing() || isDestroyed()) return;
        try {
            ProcessCameraProvider provider = future.get();
            Preview preview = new Preview.Builder().build();
            preview.setSurfaceProvider(view.getSurfaceProvider());
            analysis = new ImageAnalysis.Builder()
                    .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST).build();
            analysis.setAnalyzer(worker, this::decode);
            androidx.camera.core.Camera camera = provider.bindToLifecycle(this,
                    CameraSelector.DEFAULT_BACK_CAMERA, preview, analysis);
            camera.getCameraInfo().getCameraState().observe(this, state -> {
                CameraState.StateError error = state.getError();
                if (error != null) fail("相机错误 " + error.getCode(), error.getCause());
                else if (state.getType() == CameraState.Type.OPEN) DiagnosticLog.event("相机已开启");
            });
        } catch (Exception | LinkageError ex) {
            fail("打开后置相机失败", ex);
        }
    }

    private void decode(ImageProxy image) {
        try {
            if (finished) return;
            int w = image.getWidth(), h = image.getHeight();
            ImageProxy.PlaneProxy plane = image.getPlanes()[0];
            ByteBuffer buffer = plane.getBuffer();
            int start = buffer.position();
            if (luminance == null || luminance.length != w * h) luminance = new byte[w * h];
            for (int row = 0; row < h; row++) {
                buffer.position(start + row * plane.getRowStride());
                buffer.get(luminance, row * w, w);
            }
            PlanarYUVLuminanceSource source = new PlanarYUVLuminanceSource(
                    luminance, w, h, 0, 0, w, h, false);
            String text = reader.decode(new BinaryBitmap(new HybridBinarizer(source))).getText();
            runOnUiThread(() -> {
                if (finished || isFinishing() || isDestroyed()) return;
                finished = true;
                DiagnosticLog.event("已识别二维码");
                setResult(RESULT_OK, new Intent().putExtra(RESULT, text));
                finish();
            });
        } catch (ReaderException ignored) {
            // No readable QR in this frame.
        } catch (RuntimeException | LinkageError ex) {
            runOnUiThread(() -> fail("处理相机画面失败", ex));
        } finally {
            image.close();
        }
    }

    private void fail(String stage, Throwable error) {
        if (finished || isFinishing() || isDestroyed()) return;
        finished = true;
        DiagnosticLog.error(stage, error);
        setResult(FAILED);
        finish();
    }

    @Override protected void onDestroy() {
        finished = true;
        if (analysis != null) analysis.clearAnalyzer();
        super.onDestroy();
        worker.shutdown();
    }
}
