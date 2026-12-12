package com.droidlink.companion;

import android.Manifest;
import android.app.Application;
import android.content.Intent;
import android.net.wifi.WifiManager;
import android.provider.Settings;
import android.content.DialogInterface;

import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;

import static org.junit.Assert.*;
import static org.robolectric.Shadows.shadowOf;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public class MainActivityTest {
    private Application app;

    @Before public void setup() {
        app = RuntimeEnvironment.getApplication();
        app.getSystemService(WifiManager.class).setWifiEnabled(false);
    }

    @Test public void wifiOffOpensPanelAndScanRequestsPermission() {
        shadowOf(app).denyPermissions(Manifest.permission.CAMERA);
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            Intent panel = shadowOf(activity).getNextStartedActivity();
            assertEquals(Settings.Panel.ACTION_WIFI, panel.getAction());
            activity.findViewById(R.id.scanButton).performClick();
            assertArrayEquals(new String[]{Manifest.permission.CAMERA},
                    shadowOf(activity).getLastRequestedPermission().requestedPermissions);
        }
    }

    @Test public void scanWithPermissionUsesPrivateCameraActivity() {
        shadowOf(app).grantPermissions(Manifest.permission.CAMERA);
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            shadowOf(activity).getNextStartedActivity();
            activity.findViewById(R.id.scanButton).performClick();
            Intent scan = shadowOf(activity).getNextStartedActivity();
            assertEquals(ScanActivity.class.getName(), scan.getComponent().getClassName());
        }
    }

    @Test public void cameraPreviewCanInflateWithPermission() {
        shadowOf(app).grantPermissions(Manifest.permission.CAMERA);
        try (var controller = Robolectric.buildActivity(ScanActivity.class).create()) {
            ScanActivity activity = controller.get();
            android.view.ViewGroup content = activity.findViewById(android.R.id.content);
            assertFalse(activity.isFinishing());
            assertTrue(((android.view.ViewGroup)content.getChildAt(0)).getChildAt(0)
                    instanceof androidx.camera.view.PreviewView);
        }
    }

    @Test public void validScanReachesConfirmationWithoutLoggingTheCode() throws Exception {
        shadowOf(app).grantPermissions(Manifest.permission.CAMERA);
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            activity.findViewById(R.id.scanButton).performClick();
            var scan = shadowOf(activity).getNextStartedActivityForResult();
            activity.onActivityResult(scan.requestCode, android.app.Activity.RESULT_OK,
                    new Intent().putExtra(ScanActivity.RESULT,
                            "droidlink://pair?v=1&h=192.168.137.1&p=47800&c=716483"));
            assertTrue(ShadowAlertDialog.getLatestAlertDialog().isShowing());
            java.io.ByteArrayOutputStream output = new java.io.ByteArrayOutputStream();
            DiagnosticLog.export(output, "test");
            assertTrue(output.toString("UTF-8").contains("配对链接校验通过"));
            assertFalse(output.toString("UTF-8").contains("716483"));
        }
    }

    @Test public void scannerExitsGracefullyWhenPermissionRevoked() {
        shadowOf(app).denyPermissions(Manifest.permission.CAMERA);
        try (var controller = Robolectric.buildActivity(ScanActivity.class).create()) {
            assertTrue(controller.get().isFinishing());
            assertEquals(ScanActivity.FAILED, shadowOf(controller.get()).getResultCode());
        }
    }

    @Test public void logExportRequestsTxtDestination() {
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            shadowOf(activity).getNextStartedActivity();
            activity.findViewById(R.id.logButton).performClick();
            ShadowAlertDialog.getLatestAlertDialog().getButton(DialogInterface.BUTTON_POSITIVE).performClick();
            shadowOf(android.os.Looper.getMainLooper()).idle();
            Intent save = shadowOf(activity).getNextStartedActivity();
            assertEquals(Intent.ACTION_CREATE_DOCUMENT, save.getAction());
            assertEquals("text/plain", save.getType());
            assertTrue(save.getStringExtra(Intent.EXTRA_TITLE).endsWith(".txt"));
        }
    }
}
