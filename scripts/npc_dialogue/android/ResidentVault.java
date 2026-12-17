package dev.blockiverse.pilot;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;
import java.io.File;
import java.io.FileNotFoundException;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** One encrypted memory book per Android application user. Never backed up. */
public final class ResidentVault {
    private static final String STORE = "AndroidKeyStore";
    private static final String ALIAS = "dev.blockiverse.resident-notes.v1";
    private static final String TRANSFORM = "AES/GCM/NoPadding";
    private static final int LIMIT = 65536, IV = 12;

    private ResidentVault() {}

    private static AtomicFile file(Context context) {
        File dir = context.getNoBackupFilesDir();
        if (dir == null) throw new IllegalStateException();
        return new AtomicFile(new File(dir, "resident-notes.bin"));
    }

    private static KeyStore store() throws Exception {
        KeyStore keyStore = KeyStore.getInstance(STORE);
        keyStore.load(null);
        return keyStore;
    }

    private static SecretKey key(boolean create) throws Exception {
        KeyStore keyStore = store();
        if (keyStore.containsAlias(ALIAS)) return (SecretKey) keyStore.getKey(ALIAS, null);
        if (!create) throw new IllegalStateException();
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE);
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256).setRandomizedEncryptionRequired(true).build());
        return generator.generateKey();
    }

    public static synchronized String read(Context context) throws Exception {
        AtomicFile input = file(context);
        byte[] data;
        try {
            data = input.readFully();
        } catch (FileNotFoundException missing) {
            if (input.getBaseFile().exists() || store().containsAlias(ALIAS)) throw missing;
            return "";
        }
        if (data.length < IV + 16 || data.length > LIMIT + IV + 16) throw new IOException();
        Cipher cipher = Cipher.getInstance(TRANSFORM);
        cipher.init(Cipher.DECRYPT_MODE, key(false), new GCMParameterSpec(128, data, 0, IV));
        cipher.updateAAD(ALIAS.getBytes(StandardCharsets.UTF_8));
        return new String(cipher.doFinal(data, IV, data.length - IV), StandardCharsets.UTF_8);
    }

    public static synchronized void write(Context context, String record) throws Exception {
        byte[] plain = record.getBytes(StandardCharsets.UTF_8);
        if (plain.length == 0 || plain.length > LIMIT) throw new IOException();
        Cipher cipher = Cipher.getInstance(TRANSFORM);
        cipher.init(Cipher.ENCRYPT_MODE, key(true));
        cipher.updateAAD(ALIAS.getBytes(StandardCharsets.UTF_8));
        byte[] data = cipher.doFinal(plain);
        if (cipher.getIV().length != IV) throw new IOException();
        AtomicFile output = file(context);
        FileOutputStream stream = output.startWrite();
        try {
            stream.write(cipher.getIV());
            stream.write(data);
            output.finishWrite(stream);
        } catch (Exception ex) {
            output.failWrite(stream);
            throw ex;
        }
    }

    public static synchronized void reset(Context context) throws Exception {
        store().deleteEntry(ALIAS);
        file(context).delete();
    }
}
