package com.droidlink.companion;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.ByteArrayOutputStream;
import java.io.File;

import static org.junit.Assert.*;

public class DiagnosticLogTest {
    @Rule public TemporaryFolder directory = new TemporaryFolder();

    @Test public void crashIsReadableAfterRestartWithoutSecrets() throws Exception {
        File folder = directory.newFolder();
        DiagnosticLog.init(folder);
        DiagnosticLog.event("扫码开始");
        DiagnosticLog.crash(new IllegalStateException("Bearer secret-value",
                new SecurityException("droidlink://pair?c=123456")));
        DiagnosticLog.init(folder);
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        DiagnosticLog.export(output, "测试机");
        String text = output.toString("UTF-8");
        assertTrue(text.startsWith("\uFEFF测试机"));
        assertTrue(text.contains("扫码开始"));
        assertTrue(text.contains("FATAL"));
        assertTrue(text.contains("SecurityException"));
        assertTrue(text.contains("DiagnosticLogTest.java"));
        assertFalse(text.contains("secret-value"));
        assertFalse(text.contains("droidlink://pair"));
    }

    @Test public void rotatesAndClearsBothFiles() throws Exception {
        DiagnosticLog.init(directory.newFolder());
        for (int i = 0; i < 750; i++) DiagnosticLog.event("x".repeat(1024));
        DiagnosticLog.event("latest");
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        DiagnosticLog.export(output, "");
        assertTrue(output.size() <= 2 * DiagnosticLog.LIMIT + 10);
        assertTrue(output.toString("UTF-8").contains("latest"));
        assertTrue(DiagnosticLog.clear());
        output.reset();
        DiagnosticLog.export(output, "");
        assertTrue(output.size() < 10);
    }
}
