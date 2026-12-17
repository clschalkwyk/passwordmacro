package local.passwordmacro;

import android.app.PendingIntent;
import android.app.assist.AssistStructure;
import android.content.Intent;
import android.os.CancellationSignal;
import android.service.autofill.*;
import android.view.autofill.AutofillId;
import android.widget.RemoteViews;
import android.text.InputType;
import java.util.Arrays;

public final class Fill extends AutofillService {
    static RemoteViews prompt(String text) {
        RemoteViews view = new RemoteViews("android", android.R.layout.simple_list_item_1);
        view.setTextViewText(android.R.id.text1, text);
        return view;
    }

    private AutofillId find(AssistStructure.ViewNode node) {
        if (node.getWebDomain() != null || "android.webkit.WebView".equals(node.getClassName())) return null;
        int type = node.getInputType();
        boolean password = (type & InputType.TYPE_MASK_CLASS) == InputType.TYPE_CLASS_TEXT &&
            (type & InputType.TYPE_MASK_VARIATION) == InputType.TYPE_TEXT_VARIATION_PASSWORD;
        String[] hints = node.getAutofillHints();
        if (node.isFocused() && (password || (hints != null && Arrays.asList(hints).contains("password"))))
            return node.getAutofillId();
        for (int i = 0; i < node.getChildCount(); i++) {
            AutofillId found = find(node.getChildAt(i));
            if (found != null) return found;
        }
        return null;
    }

    public void onFillRequest(FillRequest request, CancellationSignal cancel, FillCallback callback) {
        var contexts = request.getFillContexts();
        AssistStructure form = contexts.get(contexts.size()-1).getStructure();
        for (int i = 0; i < form.getWindowNodeCount(); i++) {
            AutofillId field = find(form.getWindowNodeAt(i).getRootViewNode());
            if (field == null) continue;
            Intent intent = new Intent(this, Unlock.class)
                .putExtra("field", field).putExtra("app", form.getActivityComponent().getPackageName());
            PendingIntent auth = PendingIntent.getActivity(this, request.getId(), intent,
                PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_ONE_SHOT | PendingIntent.FLAG_CANCEL_CURRENT);
            callback.onSuccess(new FillResponse.Builder().setAuthentication(new AutofillId[]{field},
                auth.getIntentSender(), prompt("Unlock Password Macro")).build());
            return;
        }
        callback.onSuccess(null);
    }

    public void onSaveRequest(SaveRequest request, SaveCallback callback) { callback.onSuccess(); }
}
