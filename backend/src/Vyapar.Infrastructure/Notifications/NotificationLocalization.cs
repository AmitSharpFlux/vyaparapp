using System.Text;
using Vyapar.Application.Notifications;
using Vyapar.Domain.Entities.Users;

namespace Vyapar.Infrastructure.Notifications;

/// <summary>Template keys used by the notification producers.</summary>
public static class NotificationTemplateKeys
{
    public const string OrderWaiting = "order.waiting";
    public const string OrderStatus = "order.status";
    public const string Fulfillment = "fulfillment.status";
    public const string ReturnWaiting = "return.waiting";
    public const string ReturnDecided = "return.decided";
    public const string LowStock = "stock.low";
    public const string LowStockDaily = "stock.low_daily";
    public const string PaymentReceived = "payment.received";
    public const string PaymentRemindersStaff = "payment.reminders_staff";
    public const string OverdueInvoices = "invoice.overdue";
    public const string DailySales = "sales.daily";
    public const string ReportReady = "report.ready";
    public const string ReportFailed = "report.failed";

    /// <summary>Optional suffix appended to the body when the template has a <c>remark</c> argument.</summary>
    public const string RemarkSuffix = "remark";
}

/// <summary>
/// Notification text in the recipient's language. English is the producer's own text (so English wording stays next to
/// the code that builds it); Hindi and Marathi come from the templates below. Missing translations fall back to
/// English, so adding a language never breaks a notification. These are UI strings only: names of products,
/// customers and shops (master data) are inserted as they were entered.
/// </summary>
public static class NotificationLocalizer
{
    private sealed record Text(string Title, string Body);

    private static readonly Dictionary<string, Dictionary<string, Text>> Templates = new(StringComparer.Ordinal)
    {
        [UserLanguages.Hindi] = new(StringComparer.Ordinal)
        {
            [NotificationTemplateKeys.OrderWaiting] = new("{order} पुष्टि की प्रतीक्षा में", "{customer} का ऑर्डर {order} {from} से {to} में गया।"),
            [NotificationTemplateKeys.OrderStatus] = new("{order}: {to}", "{customer} का ऑर्डर {order} {from} से {to} में गया।"),
            [NotificationTemplateKeys.Fulfillment] = new("{order} पूर्ति #{number}: {status}", "{customer} के बल्क ऑर्डर {order} की पूर्ति #{number} अब {status} है।"),
            [NotificationTemplateKeys.ReturnWaiting] = new("रिटर्न {number} को अनुमोदन चाहिए", "{customer} का रिटर्न {number} ({amount}) अब {status} है।"),
            [NotificationTemplateKeys.ReturnDecided] = new("रिटर्न {number}: {status}", "{customer} का रिटर्न {number} ({amount}) अब {status} है।"),
            [NotificationTemplateKeys.LowStock] = new("कम स्टॉक: {sku}", "{warehouse} में {product} ({sku}) घटकर {available} रह गया है, जो न्यूनतम {minimum} के बराबर या उससे कम है।"),
            [NotificationTemplateKeys.LowStockDaily] = new("{count} आइटम न्यूनतम स्टॉक पर या उससे कम", "{date} तक {count} स्टॉक पंक्तियाँ न्यूनतम मात्रा पर या उससे कम हैं। समीक्षा करें और दोबारा ऑर्डर करें।"),
            [NotificationTemplateKeys.PaymentReceived] = new("भुगतान {number} प्राप्त", "{customer} से {method} द्वारा {amount} प्राप्त हुए।"),
            [NotificationTemplateKeys.PaymentRemindersStaff] = new("{count} चालान भुगतान हेतु देय", "{total} के {count} चालान {days} दिनों में देय हैं या अतिदेय हैं। {queued} ग्राहक अनुस्मारक कतार में रखे गए (केवल तब भेजे जाते हैं जब भुगतान अनुस्मारकों के लिए ई-मेल चालू हो)।"),
            [NotificationTemplateKeys.OverdueInvoices] = new("{count} अतिदेय चालान", "{total} बकाया वाले {count} चालान अपनी नियत तिथि पार कर चुके हैं; सबसे पुराना {oldest} को देय था।"),
            [NotificationTemplateKeys.DailySales] = new("{date} का बिक्री सारांश", "{invoices} चालानों में {invoiced} का बिल बना; {collected} वसूल हुए; {orders} नए ऑर्डर।"),
            [NotificationTemplateKeys.ReportReady] = new("{report} निर्यात तैयार है", "आपका {format} निर्यात ({rows} पंक्तियाँ) \"मेरे निर्यात\" से डाउनलोड किया जा सकता है।"),
            [NotificationTemplateKeys.ReportFailed] = new("{report} निर्यात विफल", "निर्यात नहीं बन सका: {error}"),
            [NotificationTemplateKeys.RemarkSuffix] = new(string.Empty, " टिप्पणी: {remark}"),
        },
        [UserLanguages.Marathi] = new(StringComparer.Ordinal)
        {
            [NotificationTemplateKeys.OrderWaiting] = new("{order} पुष्टीच्या प्रतीक्षेत", "{customer} यांची ऑर्डर {order} {from} वरून {to} मध्ये गेली."),
            [NotificationTemplateKeys.OrderStatus] = new("{order}: {to}", "{customer} यांची ऑर्डर {order} {from} वरून {to} मध्ये गेली."),
            [NotificationTemplateKeys.Fulfillment] = new("{order} पूर्तता #{number}: {status}", "{customer} यांच्या बल्क ऑर्डर {order} ची पूर्तता #{number} आता {status} आहे."),
            [NotificationTemplateKeys.ReturnWaiting] = new("परतावा {number} ला मंजुरी हवी", "{customer} यांचा परतावा {number} ({amount}) आता {status} आहे."),
            [NotificationTemplateKeys.ReturnDecided] = new("परतावा {number}: {status}", "{customer} यांचा परतावा {number} ({amount}) आता {status} आहे."),
            [NotificationTemplateKeys.LowStock] = new("कमी साठा: {sku}", "{warehouse} येथे {product} ({sku}) {available} पर्यंत कमी झाला आहे, जो किमान {minimum} इतका किंवा त्यापेक्षा कमी आहे."),
            [NotificationTemplateKeys.LowStockDaily] = new("{count} वस्तू किमान साठ्याइतक्या किंवा कमी", "{date} रोजी {count} साठा ओळी किमान प्रमाणाइतक्या किंवा कमी आहेत. तपासा आणि पुन्हा मागवा."),
            [NotificationTemplateKeys.PaymentReceived] = new("देयक {number} प्राप्त", "{customer} यांच्याकडून {method} द्वारे {amount} मिळाले."),
            [NotificationTemplateKeys.PaymentRemindersStaff] = new("{count} बीजके देय", "{total} ची {count} बीजके {days} दिवसांत देय आहेत किंवा थकीत आहेत. {queued} ग्राहक स्मरणपत्रे रांगेत ठेवली (देयक स्मरणपत्रांसाठी ई-मेल चालू असेल तरच पाठवली जातात)."),
            [NotificationTemplateKeys.OverdueInvoices] = new("{count} थकीत बीजके", "{total} थकबाकी असलेली {count} बीजके देय तारखेपलीकडे गेली आहेत; सर्वात जुने {oldest} रोजी देय होते."),
            [NotificationTemplateKeys.DailySales] = new("{date} चा विक्री सारांश", "{invoices} बीजकांमध्ये {invoiced} चे बिल झाले; {collected} वसूल झाले; {orders} नवीन ऑर्डर."),
            [NotificationTemplateKeys.ReportReady] = new("{report} निर्यात तयार आहे", "तुमचा {format} निर्यात ({rows} ओळी) \"माझे निर्यात\" येथून डाउनलोड करता येईल."),
            [NotificationTemplateKeys.ReportFailed] = new("{report} निर्यात अयशस्वी", "निर्यात तयार होऊ शकला नाही: {error}"),
            [NotificationTemplateKeys.RemarkSuffix] = new(string.Empty, " शेरा: {remark}"),
        },
    };

    /// <summary>Status and other code labels, for <c>@code</c> arguments.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Labels = new(StringComparer.Ordinal)
    {
        [UserLanguages.Hindi] = new(StringComparer.Ordinal)
        {
            ["new"] = "नया", ["draft"] = "मसौदा", ["pending_confirmation"] = "पुष्टि लंबित", ["confirmed"] = "पुष्टि हुई",
            ["processing"] = "प्रक्रिया में", ["ready_for_collection"] = "ले जाने के लिए तैयार", ["completed"] = "पूर्ण", ["cancelled"] = "रद्द",
            ["pending"] = "लंबित", ["scheduled"] = "निर्धारित", ["in_progress"] = "प्रगति में", ["partially_completed"] = "आंशिक रूप से पूर्ण",
            ["pending_approval"] = "अनुमोदन लंबित", ["approved"] = "स्वीकृत", ["rejected"] = "अस्वीकृत",
        },
        [UserLanguages.Marathi] = new(StringComparer.Ordinal)
        {
            ["new"] = "नवीन", ["draft"] = "मसुदा", ["pending_confirmation"] = "पुष्टी प्रलंबित", ["confirmed"] = "पुष्टी झाली",
            ["processing"] = "प्रक्रियेत", ["ready_for_collection"] = "घेऊन जाण्यासाठी तयार", ["completed"] = "पूर्ण", ["cancelled"] = "रद्द",
            ["pending"] = "प्रलंबित", ["scheduled"] = "नियोजित", ["in_progress"] = "प्रगतीपथावर", ["partially_completed"] = "अंशतः पूर्ण",
            ["pending_approval"] = "मंजुरी प्रलंबित", ["approved"] = "मंजूर", ["rejected"] = "नाकारले",
        },
    };

    /// <summary>Title and body of <paramref name="request"/> for a recipient who reads <paramref name="language"/>.</summary>
    public static (string Title, string Body) Render(NotificationRequest request, string? language)
    {
        ArgumentNullException.ThrowIfNull(request);
        var lang = UserLanguages.Normalize(language);
        if (lang == UserLanguages.English || request.Template is null
            || !Templates.TryGetValue(lang, out var templates) || !templates.TryGetValue(request.Template.Key, out var text))
            return (request.Title, request.Body);

        var args = request.Template.Args;
        var body = Fill(text.Body, args, lang);
        if (args.TryGetValue("remark", out var remark) && !string.IsNullOrWhiteSpace(remark) && templates.TryGetValue(NotificationTemplateKeys.RemarkSuffix, out var suffix))
            body += Fill(suffix.Body, args, lang);
        return (Fill(text.Title, args, lang), body);
    }

    /// <summary>Whether every template has a translation in every language (checked by the tests).</summary>
    public static IEnumerable<string> MissingTranslations()
    {
        var keys = typeof(NotificationTemplateKeys).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);
        foreach (var lang in UserLanguages.All.Where(l => l != UserLanguages.English))
        foreach (var key in keys)
            if (!Templates.TryGetValue(lang, out var t) || !t.ContainsKey(key)) yield return $"{lang}:{key}";
    }

    private static string Fill(string template, IReadOnlyDictionary<string, string> args, string lang)
    {
        var result = new StringBuilder(template.Length + 64);
        for (var i = 0; i < template.Length; i++)
        {
            var end = template[i] == '{' ? template.IndexOf('}', i + 1) : -1;
            if (end < 0)
            {
                result.Append(template[i]);
                continue;
            }

            var name = template[(i + 1)..end];
            result.Append(args.TryGetValue(name, out var value) ? Value(value, lang) : string.Empty);
            i = end;
        }

        return result.ToString();
    }

    private static string Value(string value, string lang)
    {
        if (!value.StartsWith('@')) return value;
        var code = value[1..];
        return Labels.TryGetValue(lang, out var labels) && labels.TryGetValue(code, out var label) ? label : NotificationText.Label(code);
    }
}
