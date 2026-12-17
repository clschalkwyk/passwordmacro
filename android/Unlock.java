package local.passwordmacro;

import android.app.Activity;
import android.content.*;
import android.hardware.biometrics.*;
import android.os.*;
import android.security.keystore.*;
import android.service.autofill.*;
import android.util.Base64;
import android.view.*;
import android.view.autofill.*;
import android.widget.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Arrays;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;
import org.json.*;

public class Unlock extends Activity {
    private static final int AUTH = BiometricManager.Authenticators.BIOMETRIC_STRONG |
        BiometricManager.Authenticators.DEVICE_CREDENTIAL;
    private static final String ALIAS = "pm-device";
    private SharedPreferences prefs;
    private LinearLayout panel;
    private EditText address, code;
    private TextView status;
    private final Handler timer = new Handler(Looper.getMainLooper());
    private int generation;
    private boolean prompting;

    public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        prefs = getSharedPreferences("vault", MODE_PRIVATE);
        ScrollView scroll = new ScrollView(this);
        panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(48, 110, 48, 80);
        scroll.addView(panel);
        setContentView(scroll);
        lock();
    }

    private TextView label(String value, int size) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextSize(size);
        text.setPadding(0, 20, 0, 20);
        panel.addView(text);
        return text;
    }

    private void button(String title, View.OnClickListener click) {
        Button button = new Button(this);
        button.setText(title);
        button.setAllCaps(false);
        button.setOnClickListener(click);
        panel.addView(button);
    }

    private void lock() {
        generation++;
        timer.removeCallbacksAndMessages(null);
        panel.removeAllViews();
        label("Password Macro", 28);
        address = new EditText(this);
        address.setHint("PC address · 192.168.1.20");
        address.setText(prefs.getString("ip", ""));
        address.setSingleLine();
        panel.addView(address);
        code = new EditText(this);
        code.setHint("Private pairing key");
        code.setInputType(129);
        code.setSaveEnabled(false);
        code.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        if (!prefs.contains("key")) {
            label("On your PC, open Devices and choose Pair device.", 16);
            panel.addView(code);
        }
        button(prefs.contains("key") ? "Unlock and sync" : "Pair and unlock", v -> authenticate(false));
        if (prefs.contains("key")) button("Forget this device", v -> authenticate(true));
        status = label("", 16);
    }

    private void authenticate(boolean forget) {
        if (prompting) return;
        prompting = true;
        new BiometricPrompt.Builder(this).setTitle(forget ? "Erase local vault" : "Unlock Password Macro")
            .setAllowedAuthenticators(AUTH).build().authenticate(new CancellationSignal(), getMainExecutor(),
                new BiometricPrompt.AuthenticationCallback() {
                    public void onAuthenticationError(int id, CharSequence error) {
                        prompting = false;
                        status.setText(error);
                    }
                    public void onAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result) {
                        prompting = false;
                        if (isFinishing() || isDestroyed()) return;
                        try {
                            if (forget) {
                                KeyStore store = KeyStore.getInstance("AndroidKeyStore");
                                store.load(null);
                                store.deleteEntry(ALIAS);
                                prefs.edit().clear().commit();
                                lock();
                                return;
                            }
                            unlock();
                        } catch (Exception error) {
                            status.setText("Check your pairing key and screen lock, then retry.");
                        }
                    }
                });
    }

    private SecretKey wrappingKey(boolean create) throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (!create) return (SecretKey) store.getKey(ALIAS, null);
        KeyGenerator gen = KeyGenerator.getInstance("AES", "AndroidKeyStore");
        gen.init(new KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setUserAuthenticationRequired(true).setUserAuthenticationParameters(30,
                KeyProperties.AUTH_BIOMETRIC_STRONG | KeyProperties.AUTH_DEVICE_CREDENTIAL).build());
        return gen.generateKey();
    }

    private byte[] decode(String name) { return Base64.decode(prefs.getString(name, ""), Base64.DEFAULT); }
    private String encode(byte[] value) { return Base64.encodeToString(value, Base64.NO_WRAP); }

    private void unlock() throws Exception {
        String host = address.getText().toString().trim();
        byte[] secret;
        boolean paired = prefs.contains("key");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        if (paired) {
            cipher.init(Cipher.DECRYPT_MODE, wrappingKey(false), new GCMParameterSpec(128, decode("iv")));
            secret = cipher.doFinal(decode("key"));
        } else {
            secret = Base64.decode(code.getText().toString().trim(), Base64.DEFAULT);
            if (secret.length != 32) throw new IllegalArgumentException();
            cipher.init(Cipher.ENCRYPT_MODE, wrappingKey(true));
        }
        SharedPreferences.Editor update = prefs.edit().putString("ip", host);
        if (!paired) update.putString("key", encode(cipher.doFinal(secret))).putString("iv", encode(cipher.getIV()));
        int ticket = ++generation;
        status.setText("Connecting to your PC…");
        new Thread(() -> {
            try {
                byte[] packet;
                boolean online;
                try {
                    packet = Transport.fetch(host, secret);
                    if (packet.length < 92) throw new java.io.IOException();
                    online = true;
                } catch (java.io.IOException unavailable) {
                    packet = decode("cache");
                    online = false;
                }
                byte[] plain = Transport.open(packet, secret);
                JSONArray entries;
                try { entries = new JSONArray(new String(plain, StandardCharsets.UTF_8)); }
                finally { Arrays.fill(plain, (byte)0); }
                boolean fresh = online;
                if (fresh) update.putString("cache", encode(packet));
                runOnUiThread(() -> {
                    if (ticket != generation || isFinishing() || isDestroyed()) return;
                    if (fresh) update.apply();
                    code.setText("");
                    showEntries(entries, fresh);
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (ticket == generation) status.setText("Cannot verify vault. Check the PC, network and key.");
                });
            } finally { Arrays.fill(secret, (byte)0); }
        }).start();
    }

    private void showEntries(JSONArray entries, boolean fresh) {
        panel.removeAllViews();
        label(fresh ? "Synced with PC" : "Offline · saved copy", 22);
        button("Lock", v -> lock());
        boolean filling = getClass() == Unlock.class;
        String app = filling ? getIntent().getStringExtra("app") : null;
        if (filling) label("Fill in " + app, 16);
        int count = 0;
        for (int i = 0; i < entries.length(); i++) {
            JSONObject entry = entries.optJSONObject(i);
            if (entry == null || (filling && !entry.optString("App").equals(app))) continue;
            count++;
            button(entry.optString("Label"), v -> {
                String password = entry.optString("Password");
                if (filling) {
                    AutofillId field = getIntent().getParcelableExtra("field");
                    Dataset dataset = new Dataset.Builder(Fill.prompt(entry.optString("Label")))
                        .setValue(field, AutofillValue.forText(password)).build();
                    FillResponse response = new FillResponse.Builder().addDataset(dataset).build();
                    setResult(RESULT_OK, new Intent().putExtra(AutofillManager.EXTRA_AUTHENTICATION_RESULT, response));
                    finish();
                } else {
                    panel.removeAllViews();
                    label(entry.optString("Label"), 22);
                    label(password, 20);
                    button("Hide and lock", view -> lock());
                }
            });
        }
        if (count == 0) label("No passwords shared for this device or app.", 16);
        timer.postDelayed(this::lock, 60000);
    }

    protected void onStop() {
        super.onStop();
        lock();
    }
}
