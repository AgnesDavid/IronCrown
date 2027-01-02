package com.DefaultCompany.IronCrown;

import android.app.Activity;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * IronCrown Android file picker (Storage Access Framework).
 *
 * A transparent secondary Activity: Unity starts it with an Intent; it starts
 * ACTION_OPEN_DOCUMENT / ACTION_CREATE_DOCUMENT, copies the selected URI to or
 * from an app-private cache path, then writes OK / CANCEL / ERR:<msg> to the
 * status file and finishes. Unity polls the status file after it resumes.
 *
 * This avoids replacing Unity's main activity and avoids calling into the
 * UnityPlayer Java API. No storage permission is required: SAF grants access
 * to the exact document the user picked.
 */
public class FilePickerActivity extends Activity
{
    private static final int REQ_OPEN = 1001;
    private static final int REQ_SAVE = 1002;

    private String statusPath;
    private String dataPath;
    private String namePath;
    private String mime;
    private static final long DEFAULT_MAX_COPY_BYTES = 16L * 1024L * 1024L;
    private static final long HARD_MAX_COPY_BYTES = 64L * 1024L * 1024L;
    private long maxCopyBytes = DEFAULT_MAX_COPY_BYTES;

    @Override
    protected void onCreate(Bundle savedInstanceState)
    {
        super.onCreate(savedInstanceState);
        // Config changes are declared in the manifest; if Android still recreates
        // this transparent activity, do not launch a second picker.
        if (savedInstanceState != null)
        {
            finishWith("ERR:activity recreated");
            return;
        }
        Intent src = getIntent();
        String mode = src != null ? src.getStringExtra("mode") : null;
        statusPath = src != null ? src.getStringExtra("status") : null;
        dataPath = src != null ? src.getStringExtra("path") : null;
        namePath = src != null ? src.getStringExtra("namePath") : null;
        mime = src != null ? src.getStringExtra("mime") : null;
        long requestedMax = src != null ? src.getLongExtra("maxBytes", 0L) : 0L;
        if (requestedMax > 0L) maxCopyBytes = Math.min(requestedMax, HARD_MAX_COPY_BYTES);

        if ("open".equals(mode))
        {
            Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType("*/*");
            startActivityForResult(i, REQ_OPEN);
        }
        else if ("save".equals(mode))
        {
            Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType(mime != null && mime.length() > 0 ? mime : "application/octet-stream");
            String suggest = src != null ? src.getStringExtra("name") : null;
            if (suggest != null && suggest.length() > 0) i.putExtra(Intent.EXTRA_TITLE, suggest);
            startActivityForResult(i, REQ_SAVE);
        }
        else
        {
            finishWith("ERR:bad mode");
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data)
    {
        super.onActivityResult(requestCode, resultCode, data);
        if (resultCode != RESULT_OK || data == null || data.getData() == null)
        {
            finishWith("CANCEL");
            return;
        }

        Uri uri = data.getData();
        try
        {
            if (requestCode == REQ_OPEN)
            {
                if (dataPath == null) { finishWith("ERR:no data path"); return; }
                InputStream in = getContentResolver().openInputStream(uri);
                if (in == null) { finishWith("ERR:open failed"); return; }
                OutputStream out = new FileOutputStream(dataPath);
                try { copy(in, out, maxCopyBytes); }
                finally { closeQuietly(in); closeQuietly(out); }
                writeDisplayName(uri);
                finishWith("OK");
            }
            else if (requestCode == REQ_SAVE)
            {
                if (dataPath == null) { finishWith("ERR:no data path"); return; }
                OutputStream out = getContentResolver().openOutputStream(uri, "wt");
                if (out == null) { finishWith("ERR:save failed"); return; }
                InputStream in = new FileInputStream(dataPath);
                try { copy(in, out, maxCopyBytes); }
                finally { closeQuietly(in); closeQuietly(out); }
                finishWith("OK");
            }
            else
            {
                finishWith("ERR:bad request");
            }
        }
        catch (Exception e)
        {
            finishWith("ERR:" + String.valueOf(e.getMessage()));
        }
    }

    private static void copy(InputStream in, OutputStream out, long limit) throws IOException
    {
        byte[] buf = new byte[8192];
        int n;
        long total = 0;
        while ((n = in.read(buf)) > 0)
        {
            total += n;
            if (total > limit) throw new IOException("file too large (limit " + (limit / (1024 * 1024)) + " MB)");
            out.write(buf, 0, n);
        }
        out.flush();
    }

    private static void closeQuietly(java.io.Closeable c)
    {
        if (c == null) return;
        try { c.close(); } catch (Exception ignored) { }
    }

    private void writeDisplayName(Uri uri)
    {
        if (namePath == null || uri == null) return;
        Cursor c = null;
        try
        {
            c = getContentResolver().query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null);
            if (c != null && c.moveToFirst())
            {
                int idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (idx >= 0)
                {
                    String name = c.getString(idx);
                    if (name != null)
                    {
                        FileOutputStream fo = new FileOutputStream(namePath);
                        try { fo.write(name.getBytes("UTF-8")); }
                        finally { fo.close(); }
                    }
                }
            }
        }
        catch (Exception ignored) { }
        finally { if (c != null) { try { c.close(); } catch (Exception ignored) { } } }
    }

    private void finishWith(String status)
    {
        try
        {
            if (statusPath != null)
            {
                File f = new File(statusPath);
                File tmp = new File(statusPath + ".tmp");
                FileOutputStream fo = new FileOutputStream(tmp);
                try { fo.write(status.getBytes("UTF-8")); }
                finally { fo.close(); }
                if (f.exists()) f.delete();
                if (!tmp.renameTo(f))
                {
                    FileOutputStream direct = new FileOutputStream(f);
                    try { direct.write(status.getBytes("UTF-8")); }
                    finally { direct.close(); }
                    tmp.delete();
                }
            }
        }
        catch (Exception ignored) { }
        finish();
    }
}
