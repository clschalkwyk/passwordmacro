package local.passwordmacro;

import java.io.*;
import java.net.*;
import java.security.*;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.spec.*;

final class Transport {
    static byte[] fetch(String address, byte[] key) throws Exception {
        if (!address.matches("[0-9.]+") || !InetAddress.getByName(address).isSiteLocalAddress())
            throw new IOException("Use the private IPv4 address shown on the PC.");
        byte[] request = new byte[64];
        new SecureRandom().nextBytes(request);
        System.arraycopy(MessageDigest.getInstance("SHA-256").digest(key), 0, request, 0, 32);
        try (Socket socket = new Socket()) {
            socket.connect(new InetSocketAddress(address, 48731), 3500);
            socket.setSoTimeout(5000);
            socket.getOutputStream().write(request);
            ByteArrayOutputStream result = new ByteArrayOutputStream();
            result.write(request);
            byte[] buffer = new byte[8192];
            int n;
            while ((n = socket.getInputStream().read(buffer)) != -1) {
                if (result.size() + n > 2000000) throw new IOException("Vault too large");
                result.write(buffer, 0, n);
            }
            return result.toByteArray();
        }
    }

    static byte[] open(byte[] packet, byte[] key) throws Exception {
        if (packet.length < 92) throw new IOException("Incomplete response");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, new SecretKeySpec(key, "AES"), new GCMParameterSpec(128, packet, 64, 12));
        cipher.updateAAD(packet, 0, 64);
        return cipher.doFinal(packet, 76, packet.length - 76);
    }
}
