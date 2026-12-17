package local.passwordmacro;

import java.nio.charset.StandardCharsets;
import java.util.Base64;
import javax.crypto.AEADBadTagException;

public class Interop {
    public static void main(String[] args) throws Exception {
        byte[] response = Base64.getDecoder().decode(args[0]);
        byte[] packet = new byte[64 + response.length];
        System.arraycopy(response, 0, packet, 64, response.length);
        String json = new String(Transport.open(packet, new byte[32]), StandardCharsets.UTF_8);
        if (!json.contains("synthetic-") || !json.contains("local.example")) throw new AssertionError();
        packet[50] ^= 1;
        try {
            Transport.open(packet, new byte[32]);
            throw new AssertionError("Replay accepted");
        } catch (AEADBadTagException expected) {
            System.out.println("Windows to Java decryption and challenge verification passed");
        }
    }
}
