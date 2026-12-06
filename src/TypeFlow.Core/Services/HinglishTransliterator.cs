using System.Text;
using System.Text.RegularExpressions;

namespace TypeFlow.Core.Services;

/// <summary>
/// Converts Hindi words emitted in Devanagari script into natural Latin-script Hinglish
/// while keeping existing English words and punctuation intact and restoring English
/// loanwords written in Devanagari to real English spellings.
/// </summary>
public static partial class HinglishTransliterator
{
    internal readonly record struct DevanagariAnalysis(
        int TotalWords,
        int NativeHindiWords,
        int StrictHindiWords,
        int EnglishLoanwords,
        int UnattestedWords);

    private static readonly Lazy<Dictionary<string, string>> AttestedSpellings = new(LoadAttestedSpellings);

    private static Dictionary<string, string> LoadAttestedSpellings()
    {
        using var stream = typeof(HinglishTransliterator).Assembly
            .GetManifestResourceStream("TypeFlow.Core.Data.HindiRomanizations.tsv")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var spellings = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } row)
        {
            int tab = row.IndexOf('\t');
            if (tab <= 0) continue;
            spellings.Add(row[..tab], row[(tab + 1)..]);
        }
        return spellings;
    }

    private static readonly Dictionary<string, string> CommonWords = new(StringComparer.Ordinal)
    {
        // Pronouns, demonstratives & particles
        ["मैं"] = "main", ["मैंने"] = "maine", ["मुझको"] = "mujhko", ["मुझे"] = "mujhe", ["मुझसे"] = "mujhse",
        ["हूँ"] = "hoon", ["हूं"] = "hoon", ["है"] = "hai", ["हैं"] = "hain", ["हो"] = "ho",
        ["था"] = "tha", ["थी"] = "thi", ["थे"] = "the", ["थीं"] = "thin",
        ["नहीं"] = "nahi", ["नही"] = "nahi", ["ना"] = "na", ["मत"] = "mat", ["हाँ"] = "haan", ["हां"] = "haan",
        ["जी"] = "ji", ["में"] = "mein", ["और"] = "aur", ["या"] = "ya",
        ["क्या"] = "kya", ["क्यों"] = "kyun", ["क्यूं"] = "kyun", ["क्यूँ"] = "kyun",
        ["कैसे"] = "kaise", ["कैसा"] = "kaisa", ["कैसी"] = "kaisi",
        ["कहाँ"] = "kahan", ["कहां"] = "kahan", ["कहीं"] = "kahin",
        ["यहाँ"] = "yahan", ["यहां"] = "yahan", ["यहीं"] = "yahin",
        ["वहाँ"] = "wahan", ["वहां"] = "wahan", ["वहीं"] = "wahin",
        ["जहाँ"] = "jahan", ["जहां"] = "jahan",
        ["कब"] = "kab", ["कभी"] = "kabhi", ["अब"] = "ab", ["अभी"] = "abhi", ["जब"] = "jab", ["तब"] = "tab",
        ["कौन"] = "kaun", ["किस"] = "kis", ["किसने"] = "kisne", ["किसको"] = "kisko",
        ["किसका"] = "kiska", ["किसकी"] = "kiski", ["किसके"] = "kiske",
        ["किसी"] = "kisi", ["कोई"] = "koi", ["कुछ"] = "kuch", ["सब"] = "sab", ["सभी"] = "sabhi",
        ["भी"] = "bhi", ["तो"] = "toh", ["ही"] = "hi", ["से"] = "se", ["को"] = "ko", ["तक"] = "tak",
        ["का"] = "ka", ["की"] = "ki", ["के"] = "ke", ["ने"] = "ne", ["पर"] = "par", ["पे"] = "pe",
        ["ये"] = "yeh", ["यह"] = "yeh", ["यही"] = "yehi", ["वो"] = "woh", ["वह"] = "woh", ["वही"] = "wahi", ["वे"] = "we",
        ["ऐसा"] = "aisa", ["ऐसी"] = "aisi", ["ऐसे"] = "aise", ["वैसा"] = "waisa", ["वैसी"] = "waisi", ["वैसे"] = "waise",
        ["जैसा"] = "jaisa", ["जैसी"] = "jaisi", ["जैसे"] = "jaise",
        ["बार"] = "baar", ["फिर"] = "phir", ["बस"] = "bas", ["कि"] = "ki", ["जो"] = "jo", ["हर"] = "har",
        ["सारा"] = "saara", ["सारी"] = "saari", ["सारे"] = "saare",
        ["दूसरा"] = "doosra", ["दूसरी"] = "doosri", ["दूसरे"] = "doosre",
        ["तीसरा"] = "teesra", ["तीसरी"] = "teesri", ["तीसरे"] = "teesre",
        ["दोनों"] = "dono", ["तीनों"] = "teeno", ["चारों"] = "chaaro",
        ["तभी"] = "tabhi", ["उसी"] = "usi", ["इसी"] = "isi",
        ["हम"] = "hum", ["हमने"] = "humne", ["हमको"] = "humko", ["हमें"] = "hamein",
        ["तुम"] = "tum", ["तुमने"] = "tumne", ["तुमको"] = "tumko", ["तुम्हें"] = "tumhe",
        ["आप"] = "aap", ["आपने"] = "aapne", ["आपको"] = "aapko",
        ["तू"] = "tu", ["तुझे"] = "tujhe", ["तेरे"] = "tere",
        ["उसे"] = "use", ["उसको"] = "usko", ["उसने"] = "usne", ["उनको"] = "unko", ["उन्हें"] = "unhein", ["उन्होंने"] = "unhone",
        ["इसे"] = "ise", ["इसको"] = "isko", ["इसने"] = "isne", ["इनको"] = "inko", ["इन्हें"] = "inhein",
        ["मेरा"] = "mera", ["मेरी"] = "meri", ["मेरे"] = "mere",
        ["तेरा"] = "tera", ["तेरी"] = "teri",
        ["हमारा"] = "hamara", ["हमारी"] = "hamari", ["हमारे"] = "hamare",
        ["तुम्हारा"] = "tumhara", ["तुम्हारी"] = "tumhari", ["तुम्हारे"] = "tumhare",
        ["आपका"] = "aapka", ["आपकी"] = "aapki", ["आपके"] = "aapke",
        ["अपना"] = "apna", ["अपनी"] = "apni", ["अपने"] = "apne",
        ["उसका"] = "uska", ["उसकी"] = "uski", ["उसके"] = "uske",
        ["इसका"] = "iska", ["इसकी"] = "iski", ["इसके"] = "iske",
        ["उनका"] = "unka", ["उनकी"] = "unki", ["उनके"] = "unke",
        ["इनका"] = "inka", ["इनकी"] = "inki", ["इनके"] = "inke",

        // Common verbs & auxiliaries
        ["रहा"] = "raha", ["रही"] = "rahi", ["रहे"] = "rahe", ["रहना"] = "rehna", ["रहते"] = "rehte", ["रहता"] = "rehta", ["रहती"] = "rehti", ["रहने"] = "rehne",
        ["गया"] = "gaya", ["गई"] = "gayi", ["गयी"] = "gayi", ["गए"] = "gaye", ["गये"] = "gaye",
        ["आया"] = "aaya", ["आई"] = "aayi", ["आयी"] = "aayi", ["आए"] = "aaye", ["आये"] = "aaye",
        ["आना"] = "aana", ["आओ"] = "aao", ["आता"] = "aata", ["आती"] = "aati", ["आते"] = "aate",
        ["आऊँगा"] = "aaunga", ["आऊंगा"] = "aaunga", ["आएंगे"] = "aayenge", ["आयेंगे"] = "aayenge", ["आएगा"] = "aayega",
        ["जाना"] = "jaana", ["जाओ"] = "jao", ["जाता"] = "jaata", ["जाती"] = "jaati", ["जाते"] = "jaate",
        ["जाऊँगा"] = "jaunga", ["जाऊंगा"] = "jaunga", ["जाएंगे"] = "jayenge", ["जायेंगे"] = "jayenge", ["जाएगा"] = "jayega",
        ["कर"] = "kar", ["करो"] = "karo", ["करना"] = "karna", ["करनी"] = "karni", ["करने"] = "karne",
        ["करता"] = "karta", ["करती"] = "karti", ["करते"] = "karte", ["करके"] = "karke",
        ["किया"] = "kiya", ["की"] = "ki", ["किए"] = "kiye", ["किये"] = "kiye",
        ["करूँगा"] = "karunga", ["करूंगा"] = "karunga", ["करेंगे"] = "karenge", ["करेगा"] = "karega", ["करेगी"] = "karegi",
        ["कराना"] = "karana", ["करवाना"] = "karwana", ["करवा"] = "karwa", ["करवाओ"] = "karwao",
        ["होना"] = "hona", ["होगा"] = "hoga", ["होगी"] = "hogi", ["होंगे"] = "honge",
        ["होता"] = "hota", ["होती"] = "hoti", ["होते"] = "hote", ["होके"] = "hoke",
        ["हुआ"] = "hua", ["हुई"] = "hui", ["हुए"] = "hue",
        ["सकता"] = "sakta", ["सकती"] = "sakti", ["सकते"] = "sakte", ["चाहिए"] = "chahiye", ["चाहिये"] = "chahiye",
        ["चाहता"] = "chahta", ["चाहती"] = "chahti", ["चाहते"] = "chahte",
        ["बोल"] = "bol", ["बोलो"] = "bolo", ["बोलना"] = "bolna", ["बोलता"] = "bolta", ["बोलती"] = "bolti", ["बोलते"] = "bolte",
        ["बोला"] = "bola", ["बोली"] = "boli", ["बोले"] = "bole", ["बोलके"] = "bolke",
        ["सुन"] = "sun", ["सुनो"] = "suno", ["सुनना"] = "sunna", ["सुना"] = "suna", ["सुनाओ"] = "sunao", ["सुनाना"] = "sunana", ["सुनपा"] = "sun pa",
        ["देख"] = "dekh", ["देखो"] = "dekho", ["देखना"] = "dekhna", ["देखा"] = "dekha", ["देखी"] = "dekhi", ["देखे"] = "dekhe", ["देखते"] = "dekhte",
        ["दिखा"] = "dikha", ["दिखाओ"] = "dikhao", ["दिखाना"] = "dikhana",
        ["बता"] = "bata", ["बताओ"] = "batao", ["बताना"] = "batana", ["बताया"] = "bataya", ["बताई"] = "batai",
        ["बताऊँगा"] = "bataunga", ["बताऊंगा"] = "bataunga",
        ["पूछ"] = "pooch", ["पूछो"] = "poocho", ["पूछना"] = "poochhna", ["पूछा"] = "poochha",
        ["लिख"] = "likh", ["लिखो"] = "likho", ["लिखना"] = "likhna", ["लिखा"] = "likha",
        ["पढ़"] = "padh", ["पढ़ो"] = "padho", ["पढ़ना"] = "padhna", ["पढ़ा"] = "padha", ["पढ़ाना"] = "padhana",
        ["भेज"] = "bhej", ["भेजो"] = "bhejo", ["भेजना"] = "bhejna", ["भेजा"] = "bheja", ["भेजी"] = "bheji",
        ["दे"] = "de", ["दो"] = "do", ["देना"] = "dena", ["दिया"] = "diya", ["दिए"] = "diye", ["दिये"] = "diye", ["देते"] = "dete", ["देता"] = "deta",
        ["ले"] = "le", ["लो"] = "lo", ["लेना"] = "lena", ["लिया"] = "liya", ["लिए"] = "liye", ["लिये"] = "liye", ["लेते"] = "lete", ["लेता"] = "leta",
        ["ला"] = "la", ["लाओ"] = "lao", ["लाना"] = "laana", ["लाया"] = "laaya",
        ["रख"] = "rakh", ["रखो"] = "rakho", ["रखना"] = "rakhna", ["रखा"] = "rakha", ["रखी"] = "rakhi", ["रखे"] = "rakhe", ["रखते"] = "rakhte",
        ["मिल"] = "mil", ["मिलो"] = "milo", ["मिलना"] = "milna", ["मिला"] = "mila", ["मिली"] = "mili", ["मिले"] = "mile", ["मिलते"] = "milte", ["मिलेंगे"] = "milenge",
        ["समझ"] = "samajh", ["समझो"] = "samjho", ["समझना"] = "samajhna", ["समझा"] = "samjha", ["समझी"] = "samjhi", ["समझे"] = "samjhe", ["समझाना"] = "samjhana",
        ["सीख"] = "seekh", ["सीखो"] = "seekho", ["सीखना"] = "seekhna", ["सीखा"] = "seekha",
        ["बना"] = "bana", ["बनाओ"] = "banao", ["बनाना"] = "banana", ["बनाया"] = "banaya", ["बनाई"] = "banai", ["बनाए"] = "banaye",
        ["चल"] = "chal", ["चलो"] = "chalo", ["चलना"] = "chalna", ["चला"] = "chala", ["चली"] = "chali", ["चले"] = "chale", ["चलता"] = "chalta", ["चलती"] = "chalti", ["चलते"] = "chalte",
        ["चलाना"] = "chalana", ["रुक"] = "ruk", ["रुको"] = "ruko", ["रुकना"] = "rukna",
        ["बैठ"] = "baith", ["बैठो"] = "baitho", ["बैठा"] = "baitha", ["उठ"] = "uth", ["उठो"] = "utho", ["उठा"] = "utha", ["उठाओ"] = "uthao",
        ["सोच"] = "soch", ["सोचो"] = "socho", ["सोचना"] = "sochna", ["सोचा"] = "socha",
        ["जान"] = "jaan", ["जानना"] = "jaanna", ["जानता"] = "jaanta", ["जानती"] = "jaanti", ["जानते"] = "jaante",
        ["मान"] = "maan", ["मानो"] = "maano", ["मानना"] = "maanna",
        ["लग"] = "lag", ["लगना"] = "lagna", ["लगा"] = "laga", ["लगी"] = "lagi", ["लगे"] = "lage", ["लगता"] = "lagta", ["लगती"] = "lagti", ["लगते"] = "lagte", ["लगाना"] = "lagana",
        ["खोल"] = "khol", ["खोलो"] = "kholo", ["खोला"] = "khola", ["खोलना"] = "kholna",
        ["छोड़"] = "chhod", ["छोड़ो"] = "chhodo", ["छोड़ा"] = "chhoda", ["छोड़ना"] = "chhodna",
        ["पहुंच"] = "pahunch", ["पहुँच"] = "pahunch", ["पहुँचना"] = "pahunchna", ["पहुंचा"] = "pahuncha",
        ["पा"] = "pa", ["पाए"] = "paaye", ["पाया"] = "paaya", ["पाना"] = "paana",
        ["कह"] = "keh", ["कहो"] = "kaho", ["कहना"] = "kehna", ["कहा"] = "kaha", ["कहते"] = "kehte",

        // Connectors, adverbs, adjectives & common nouns
        ["अगर"] = "agar", ["लेकिन"] = "lekin", ["मगर"] = "magar", ["क्योंकि"] = "kyunki", ["क्यूंकि"] = "kyunki",
        ["इसलिए"] = "isliye", ["इसलिये"] = "isliye", ["वरना"] = "warna", ["बल्कि"] = "balki", ["जबकि"] = "jabki",
        ["मतलब"] = "matlab", ["यानी"] = "yaani", ["शायद"] = "shayad", ["बिल्कुल"] = "bilkul", ["बिलकुल"] = "bilkul",
        ["ज़रूर"] = "zaroor", ["जरूर"] = "zaroor", ["ज़रूरी"] = "zaroori", ["जरूरी"] = "zaroori",
        ["ज़रूरत"] = "zaroorat", ["जरूरत"] = "zaroorat",
        ["हमेशा"] = "hamesha", ["काफी"] = "kaafi", ["काफ़ी"] = "kaafi", ["एकदम"] = "ekdam",
        ["ऐसे"] = "aise", ["वैसे"] = "waise", ["जैसे"] = "jaise",
        ["इतना"] = "itna", ["इतनी"] = "itni", ["इतने"] = "itne",
        ["कितना"] = "kitna", ["कितनी"] = "kitni", ["कितने"] = "kitne",
        ["ज्यादा"] = "zyada", ["ज़्यादा"] = "zyada", ["कम"] = "kam",
        ["बहुत"] = "bahut", ["थोड़ा"] = "thoda", ["थोड़ी"] = "thodi", ["थोड़े"] = "thode", ["सिर्फ"] = "sirf", ["सिर्फ़"] = "sirf",
        ["अच्छा"] = "accha", ["अच्छी"] = "acchi", ["अच्छे"] = "acche",
        ["ठीक"] = "theek", ["बढ़िया"] = "badhiya", ["सही"] = "sahi", ["गलत"] = "galat", ["ग़लत"] = "galat",
        ["पूरा"] = "poora", ["पूरी"] = "poori", ["पूरे"] = "poore",
        ["नया"] = "naya", ["नयी"] = "nayi", ["नई"] = "nayi", ["नये"] = "naye", ["नए"] = "naye",
        ["पुराना"] = "purana", ["पुरानी"] = "purani", ["पुराने"] = "purane",
        ["बड़ा"] = "bada", ["बड़ी"] = "badi", ["बड़े"] = "bade",
        ["छोटा"] = "chhota", ["छोटी"] = "chhoti", ["छोटे"] = "chhote",
        ["पहला"] = "pehla", ["पहली"] = "pehli", ["पहले"] = "pehle",
        ["अगला"] = "agla", ["अगली"] = "agli", ["अगले"] = "agle",
        ["आखिरी"] = "aakhiri", ["आख़िरी"] = "aakhiri",
        ["भाई"] = "bhai", ["यार"] = "yaar", ["दोस्त"] = "dost", ["अरे"] = "arey", ["सर"] = "sir",
        ["कल"] = "kal", ["आज"] = "aaj", ["परसों"] = "parson", ["सुबह"] = "subah", ["शाम"] = "shaam", ["रात"] = "raat",
        ["दिन"] = "din", ["बजे"] = "baje", ["समय"] = "samay", ["वक्त"] = "waqt", ["वक़्त"] = "waqt",
        ["हफ्ता"] = "hafta", ["हफ़्ता"] = "hafta", ["महीना"] = "mahina", ["साल"] = "saal",
        ["घर"] = "ghar", ["काम"] = "kaam", ["बात"] = "baat", ["बातें"] = "baatein",
        ["चीज"] = "cheez", ["चीज़"] = "cheez", ["चीजें"] = "cheezein", ["चीज़ें"] = "cheezein",
        ["लोग"] = "log", ["लोगों"] = "logon", ["जगह"] = "jagah", ["तरह"] = "tarah", ["तरफ"] = "taraf", ["तरफ़"] = "taraf",
        ["वजह"] = "wajah", ["मदद"] = "madad", ["कोशिश"] = "koshish", ["खत्म"] = "khatam", ["ख़त्म"] = "khatam",
        ["शुरू"] = "shuru", ["तैयार"] = "taiyar", ["आसान"] = "aasaan", ["मुश्किल"] = "mushkil",
        ["आराम"] = "aaraam", ["जल्दी"] = "jaldi", ["धीरे"] = "dheere", ["पता"] = "pata",
        ["आवाज़"] = "awaaz", ["आवाज"] = "awaaz", ["शब्द"] = "shabd", ["नाम"] = "naam",
        ["पानी"] = "paani", ["खाना"] = "khana", ["चाय"] = "chai", ["पैसा"] = "paisa", ["पैसे"] = "paise",
        ["बाद"] = "baad", ["ऊपर"] = "oopar", ["नीचे"] = "neeche", ["अंदर"] = "andar", ["बाहर"] = "baahar",
        ["आगे"] = "aage", ["पीछे"] = "peeche", ["पास"] = "paas", ["साथ"] = "saath", ["सामने"] = "saamne", ["बीच"] = "beech",
        ["इधर"] = "idhar", ["उधर"] = "udhar", ["किधर"] = "kidhar",
        ["वाला"] = "wala", ["वाली"] = "wali", ["वाले"] = "wale",
        ["सच"] = "sach", ["झूठ"] = "jhooth", ["पक्का"] = "pakka", ["बाकी"] = "baaki", ["बाक़ी"] = "baaki",
        ["बंद"] = "band", ["चालू"] = "chalu", ["सीधा"] = "seedha", ["उल्टा"] = "ulta",
        ["खुद"] = "khud", ["ख़ुद"] = "khud", ["फायदा"] = "fayda", ["फ़ायदा"] = "fayda",
        ["अलावा"] = "alawa", ["बगैर"] = "bagair", ["बग़ैर"] = "bagair",
        ["लिसनिंग"] = "listening", ["सीन"] = "scene", ["घी"] = "ghee", ["मेल"] = "mail",
        ["अंग्रेजी"] = "angrezi", ["अंग्रेज़ी"] = "angrezi",
        ["फ़ाइल"] = "file", ["फ़ाइलें"] = "files", ["फ़ाइल्स"] = "files", ["फाइलें"] = "files",
        ["मोबाइल"] = "mobile", ["मैसेजेस"] = "messages", ["मैसेजेज़"] = "messages",
        ["टाइप"] = "type", ["टाइपिंग"] = "typing",

        // Hindi numbers
        ["एक"] = "ek", ["तीन"] = "teen", ["चार"] = "chaar", ["पांच"] = "paanch", ["पाँच"] = "paanch",
        ["छह"] = "chhe", ["सात"] = "saat", ["आठ"] = "aath", ["नौ"] = "nau", ["दस"] = "das",
        ["ग्यारह"] = "gyaarah", ["बारह"] = "baarah", ["बीस"] = "bees", ["तीस"] = "tees", ["पचास"] = "pachas", ["सौ"] = "sau"
    };

    // Unambiguous English words that Whisper often transcribes phonetically in Devanagari.
    // Never include native Hindi homographs here (e.g., कम, पर, दो, की, थे, वे, दे, से, पे, मत, रात, बात).
    private static readonly Dictionary<string, string> EnglishLoanwords = new(StringComparer.Ordinal)
    {
        ["इमेल"] = "email", ["ईमेल"] = "email", ["ईमेल्स"] = "emails", ["योर"] = "your", ["इनबॉक्स"] = "inbox",
        ["मीटिंग"] = "meeting", ["मीटिंग्स"] = "meetings", ["प्रोजेक्ट"] = "project", ["प्रोजेक्ट्स"] = "projects",
        ["कोड"] = "code", ["कोडिंग"] = "coding", ["बग"] = "bug", ["बग्स"] = "bugs",
        ["फाइल"] = "file", ["फाइल्स"] = "files", ["मैसेज"] = "message", ["मेसेज"] = "message",
        ["ऑफिस"] = "office", ["ऑनलाइन"] = "online", ["ऑफलाइन"] = "offline",
        ["वीडियो"] = "video", ["ऑडियो"] = "audio", ["स्क्रीन"] = "screen", ["स्क्रीनशॉट"] = "screenshot",
        ["टेस्ट"] = "test", ["टेस्टिंग"] = "testing", ["डिजाइन"] = "design", ["डिज़ाइन"] = "design",
        ["डेमो"] = "demo", ["सिस्टम"] = "system", ["फीचर"] = "feature", ["फीचर्स"] = "features",
        ["अपडेट"] = "update", ["अपडेट्स"] = "updates", ["डाउनलोड"] = "download", ["अपलोड"] = "upload",
        ["चेक"] = "check", ["फिक्स"] = "fix", ["फ़िक्स"] = "fix", ["शेयर"] = "share", ["सेंड"] = "send",
        ["कॉल"] = "call", ["कॉल्स"] = "calls", ["टाइम"] = "time", ["प्लान"] = "plan",
        ["प्रॉब्लम"] = "problem", ["प्रॉब्लम्स"] = "problems", ["आइडिया"] = "idea", ["वर्जन"] = "version", ["वर्ज़न"] = "version",
        ["ब्राउज़र"] = "browser", ["ब्राउजर"] = "browser", ["विंडोज"] = "Windows", ["विंडोज़"] = "Windows",
        ["गूगल"] = "Google", ["जॉइन"] = "join", ["स्टार्ट"] = "start", ["स्टॉप"] = "stop",
        ["क्लोज"] = "close", ["क्लोज़"] = "close", ["सेव"] = "save", ["डिलीट"] = "delete",
        ["लिंक"] = "link", ["लिंक्स"] = "links", ["टीम"] = "team", ["बॉस"] = "boss",
        ["क्लाइंट"] = "client", ["सर्वर"] = "server", ["सर्विस"] = "service", ["सर्विसेस"] = "services",
        ["बटन"] = "button", ["पेज"] = "page", ["पेजेस"] = "pages", ["बॉक्स"] = "box", ["कंटेंट"] = "content",
        ["फ्रंटएंड"] = "frontend", ["बैकएंड"] = "backend", ["यूआई"] = "UI", ["एपीआई"] = "API",
        ["डाटा"] = "data", ["डेटा"] = "data", ["डेटाबेस"] = "database", ["एरर"] = "error", ["एरर्स"] = "errors",
        ["लॉग"] = "log", ["लॉग्स"] = "logs", ["लॉगिन"] = "login", ["लॉगआउट"] = "logout",
        ["रिकॉर्ड"] = "record", ["रिकॉर्डिंग"] = "recording", ["रिपोर्ट"] = "report", ["रिपोर्ट्स"] = "reports",
        ["मॉडल"] = "model", ["मॉडल्स"] = "models", ["ग्रोक"] = "Groq", ["विस्पर"] = "Whisper",
        ["टेक्स्ट"] = "text", ["माइक"] = "mic", ["माइक्रोफोन"] = "microphone", ["माइक्रोफ़ोन"] = "microphone",
        ["लैपटॉप"] = "laptop", ["कंप्यूटर"] = "computer", ["फोन"] = "phone", ["फ़ोन"] = "phone",
        ["व्हाट्सएप"] = "WhatsApp", ["व्हाट्सऐप"] = "WhatsApp", ["स्लैक"] = "Slack", ["जीमेल"] = "Gmail",
        ["गिटहब"] = "GitHub", ["ओपनएआई"] = "OpenAI", ["चैटजीपीटी"] = "ChatGPT", ["जेमिनी"] = "Gemini",
        ["ब्रो"] = "bro", ["मैम"] = "ma'am", ["ओके"] = "ok", ["ओकेय"] = "okay",
        ["प्लीज"] = "please", ["प्लीज़"] = "please", ["सॉरी"] = "sorry", ["थैंक्स"] = "thanks", ["थैंक"] = "thank",
        ["गुड"] = "good", ["नाइस"] = "nice", ["फास्ट"] = "fast", ["फ़ास्ट"] = "fast", ["स्लो"] = "slow", ["रेडी"] = "ready",
        ["डैशबोर्ड"] = "dashboard", ["शॉर्टकट"] = "shortcut", ["शॉर्टकट्स"] = "shortcuts", ["हॉटकी"] = "hotkey",
        ["सेंटेंस"] = "sentence", ["सेंटेंसेस"] = "sentences",
        ["डिटेक्शन"] = "detection", ["डिटेक्ट"] = "detect", ["डिटेक्टेड"] = "detected",
        ["एल्गोरिदम"] = "algorithm", ["एल्गोरिथम"] = "algorithm",
        ["प्रॉपर्ली"] = "properly", ["प्रॉपर"] = "proper", ["परफेक्ट"] = "perfect", ["परफेक्टली"] = "perfectly",
        ["सॉल्यूशन"] = "solution", ["फंक्शन"] = "function", ["फ़ंक्शन"] = "function", ["फंक्शंस"] = "functions",
        ["रैंडम"] = "random", ["रैंडमली"] = "randomly", ["इंपॉर्टेंट"] = "important", ["इम्पोर्टेन्ट"] = "important",
        ["एक्चुअली"] = "actually", ["एक्चुअल"] = "actual", ["बेसिकली"] = "basically", ["नॉर्मली"] = "normally",
        ["यूजुअली"] = "usually", ["प्रोबेबली"] = "probably", ["डेफिनेटली"] = "definitely", ["ओब्वियसली"] = "obviously",
        ["एक्ज़ैक्टली"] = "exactly", ["सडनली"] = "suddenly", ["फाइनली"] = "finally", ["इमीडिएटली"] = "immediately",
        ["सिंपली"] = "simply", ["ऑटोमेटिकली"] = "automatically", ["ऑटोमैटिक"] = "automatic", ["ऑटोमेटिक"] = "automatic",
        ["करेक्ट"] = "correct", ["करेक्टली"] = "correctly", ["डायरेक्टली"] = "directly", ["ईजिली"] = "easily",
        ["समटाइम्स"] = "sometimes", ["समथिंग"] = "something", ["एनीथिंग"] = "anything", ["एवरीथिंग"] = "everything",
        ["नथिंग"] = "nothing", ["समवन"] = "someone", ["एनीवन"] = "anyone", ["एवरीवन"] = "everyone",
        ["बिकॉज"] = "because", ["बिकॉज़"] = "because", ["ऑलरेडी"] = "already", ["ऑल्वेज़"] = "always",
        ["अवेलेबल"] = "available", ["डिफरेंट"] = "different", ["डिफ़रेंट"] = "different", ["डिफरेंस"] = "difference",
        ["कंट्रोल"] = "control", ["कंट्रोलर"] = "controller", ["रिमूव"] = "remove", ["रिमूव्ड"] = "removed",
        ["इम्प्रूव"] = "improve", ["इम्प्रूव्ड"] = "improved", ["इम्प्रूवमेंट"] = "improvement",
        ["कन्फर्म"] = "confirm", ["कन्फर्मेशन"] = "confirmation", ["अपॉइंटमेंट"] = "appointment", ["रिमाइंडर"] = "reminder",
        ["डेवलपमेंट"] = "development", ["डेवलपर"] = "developer", ["परफॉरमेंस"] = "performance", ["परफॉर्मेंस"] = "performance",
        ["एक्सप्लेन"] = "explain", ["डिस्कस"] = "discuss", ["डिस्कशन"] = "discussion",
        ["रिक्वेस्ट"] = "request", ["रिस्पॉन्स"] = "response", ["रेस्पॉन्स"] = "response",
        ["इंस्टॉल"] = "install", ["इंस्टॉल्ड"] = "installed", ["रिस्टार्ट"] = "restart", ["रिफ्रेश"] = "refresh",
        ["कनेक्ट"] = "connect", ["कनेक्टेड"] = "connected", ["कनेक्शन"] = "connection", ["डिस्कनेक्ट"] = "disconnect",
        ["कैंसिल"] = "cancel", ["कैंसल"] = "cancel", ["अप्रूव"] = "approve", ["रिजेक्ट"] = "reject", ["रिप्लाई"] = "reply",
        ["सबमिट"] = "submit", ["कम्प्लीट"] = "complete", ["कम्पलीट"] = "complete", ["कंपेयर"] = "compare",
        ["कन्वर्ट"] = "convert", ["कन्वर्टिंग"] = "converting", ["जेनरेट"] = "generate", ["वैलिडेट"] = "validate",
        ["डिप्लॉय"] = "deploy", ["डिप्लॉयमेंट"] = "deployment", ["ब्रांच"] = "branch", ["कमिट"] = "commit", ["मर्ज"] = "merge",
        ["टर्मिनल"] = "terminal", ["कमांड"] = "command", ["कमांड्स"] = "commands", ["स्क्रिप्ट"] = "script",
        ["फोल्डर"] = "folder", ["फ़ोल्डर"] = "folder", ["विंडो"] = "window", ["मेनू"] = "menu", ["पैनल"] = "panel",
        ["चैनल"] = "channel", ["ग्रुप"] = "group", ["मेंबर"] = "member", ["अकाउंट"] = "account", ["पासवर्ड"] = "password",
        ["प्रोफाइल"] = "profile", ["सेटिंग"] = "setting", ["सेटिंग्स"] = "settings", ["ऑप्शन"] = "option", ["ऑप्शंस"] = "options",
        ["वेबसाइट"] = "website", ["एप्लिकेशन"] = "application", ["अप्लीकेशन"] = "application", ["इंटरनेट"] = "internet",
        ["इंटरफ़ेस"] = "interface", ["इंटरफेस"] = "interface", ["कीबोर्ड"] = "keyboard", ["माउस"] = "mouse",
        ["हार्डवेयर"] = "hardware", ["सॉफ्टवेयर"] = "software", ["नेटवर्क"] = "network", ["मेमोरी"] = "memory", ["स्टोरेज"] = "storage",
        ["प्रोसेस"] = "process", ["प्रोसेसिंग"] = "processing", ["थ्रेड"] = "thread", ["डिवाइस"] = "device",
        ["पैकेज"] = "package", ["मॉड्यूल"] = "module", ["फ्रेमवर्क"] = "framework", ["लाइब्रेरी"] = "library",
        ["कंपोनेंट"] = "component", ["वेरिएबल"] = "variable", ["स्ट्रिंग"] = "string", ["फंक्शनलिटी"] = "functionality",
        ["लिस्ट"] = "list", ["टेबल"] = "table", ["इंडेक्स"] = "index", ["क्वेरी"] = "query", ["आउटपुट"] = "output", ["इनपुट"] = "input",
        ["रिजल्ट"] = "result", ["रिज़ल्ट"] = "result", ["वैल्यू"] = "value", ["इश्यू"] = "issue", ["इश्यूज"] = "issues", ["इश्यूज़"] = "issues",
        ["स्पेलिंग"] = "spelling", ["ग्रामर"] = "grammar", ["लैंग्वेज"] = "language", ["लैंग्वेजेस"] = "languages",
        ["इंग्लिश"] = "English", ["हिंग्लिश"] = "Hinglish", ["स्पीच"] = "speech", ["वॉइस"] = "voice", ["वॉयस"] = "voice",
        ["वर्ड"] = "word", ["वर्ड्स"] = "words", ["लेटर"] = "letter", ["लेटर्स"] = "letters", ["नंबर"] = "number", ["नंबर्स"] = "numbers",
        ["मॉर्निंग"] = "morning", ["ईवनिंग"] = "evening", ["नाइट"] = "night", ["टुडे"] = "today", ["टुमॉरो"] = "tomorrow", ["यस्टरडे"] = "yesterday",
        ["मिनट"] = "minute", ["मिनट्स"] = "minutes", ["सेकंड"] = "second", ["सेकंड्स"] = "seconds", ["आवर"] = "hour", ["आवर्स"] = "hours",
        ["चेंज"] = "change", ["चेंजेस"] = "changes", ["सिलेक्ट"] = "select", ["सेलेक्ट"] = "select", ["सेलेक्टेड"] = "selected",
        ["कॉपी"] = "copy", ["पेस्ट"] = "paste", ["अंडू"] = "undo", ["रीडू"] = "redo", ["सर्च"] = "search", ["फिल्टर"] = "filter",
        ["एडिट"] = "edit", ["एडिटिंग"] = "editing", ["रिव्यू"] = "review", ["कमेंट"] = "comment", ["कमेंट्स"] = "comments",
        ["नोट्स"] = "notes", ["डॉक्यूमेंट"] = "document", ["डॉक्यूमेंट्स"] = "documents", ["टेम्पलेट"] = "template",
        ["सक्सेस"] = "success", ["सक्सेसफुली"] = "successfully", ["फेल"] = "fail", ["फ़ेल"] = "fail", ["फेल्ड"] = "failed",
        ["इनेबल"] = "enable", ["डिसेबल"] = "disable", ["वॉर्निंग"] = "warning", ["एक्सपेक्टेड"] = "expected",
        ["ट्रांसक्राइब"] = "transcribe", ["ट्रांसक्रिप्शन"] = "transcription", ["ट्रांसक्रिप्ट"] = "transcript",
        ["कन्वर्जन"] = "conversion", ["रिकग्निशन"] = "recognition", ["अंडरस्टैंड"] = "understand",
        ["प्रैक्टिस"] = "practice", ["इफेक्ट"] = "effect", ["सपोर्ट"] = "support", ["प्रोवाइड"] = "provide", ["क्रिएट"] = "create",
        ["मैनेज"] = "manage", ["मैनेजर"] = "manager", ["पब्लिश"] = "publish", ["प्रीव्यू"] = "preview", ["प्रिव्यू"] = "preview",
        ["डिस्प्ले"] = "display", ["फॉर्मेट"] = "format", ["फ़ॉर्मेट"] = "format", ["फॉर्मेटिंग"] = "formatting",
        ["डिक्शनरी"] = "dictionary", ["हिस्ट्री"] = "history", ["ओवरव्यू"] = "overview", ["स्टेटस"] = "status", ["समरी"] = "summary",
        ["डिटेल"] = "detail", ["डिटेल्स"] = "details", ["एग्जांपल"] = "example", ["सैंपल"] = "sample",
        ["क्वेश्चन"] = "question", ["क्वेश्चंस"] = "questions", ["आंसर"] = "answer", ["आंसर्स"] = "answers",
        ["टॉपिक"] = "topic", ["टास्क"] = "task", ["टास्क्स"] = "tasks", ["मीडिया"] = "media", ["प्लेयर"] = "player",
        ["कैमरा"] = "camera", ["बैटरी"] = "battery", ["चार्जर"] = "charger", ["वाईफाई"] = "WiFi", ["ब्लूटूथ"] = "Bluetooth",
        ["प्रिंट"] = "print", ["प्रिंटर"] = "printer", ["स्पीड"] = "speed", ["क्वालिटी"] = "quality", ["सिक्योरिटी"] = "security",
        ["परमिशन"] = "permission", ["प्राइवेसी"] = "privacy", ["नोटिफिकेशन"] = "notification", ["अलर्ट"] = "alert",
        ["द"] = "the", ["एंड"] = "and", ["इज़"] = "is", ["इज"] = "is", ["इफ"] = "if", ["इट"] = "it", ["ऑफ"] = "of", ["फॉर"] = "for", ["फ़ॉर"] = "for",
        ["विद"] = "with", ["फ्रॉम"] = "from", ["फ़्रॉम"] = "from", ["दिस"] = "this", ["दैट"] = "that", ["दीज़"] = "these", ["दोज़"] = "those",
        ["हैव"] = "have", ["हैज़"] = "has", ["हैड"] = "had", ["विल"] = "will", ["वुड"] = "would", ["शुड"] = "should", ["कुड"] = "could",
        ["कैन"] = "can", ["कांट"] = "can't", ["डोंट"] = "don't", ["डज़"] = "does", ["डज़ंट"] = "doesn't", ["डिड"] = "did", ["डिडंट"] = "didn't",
        ["वॉज़"] = "was", ["वाज़"] = "was", ["नॉट"] = "not", ["बट"] = "but", ["ऑर"] = "or", ["अबाउट"] = "about", ["अराउंड"] = "around",
        ["बिटवीन"] = "between", ["थ्रू"] = "through", ["ड्यूरिंग"] = "during", ["बिफोर"] = "before", ["आफ्टर"] = "after",
        ["वर्किंग"] = "working", ["वर्क"] = "work", ["स्पीकिंग"] = "speaking", ["टॉकिंग"] = "talking", ["टॉक"] = "talk",
        ["पुट्स"] = "puts", ["पुट"] = "put", ["थिंक"] = "think", ["थिंकिंग"] = "thinking", ["फील"] = "feel", ["फीलिंग"] = "feeling",
        ["यूजिंग"] = "using", ["यूज़"] = "use", ["यूज"] = "use", ["नीड"] = "need", ["नीड्स"] = "needs", ["वॉन्ट"] = "want",
        ["मेक"] = "make", ["मेकिंग"] = "making", ["टेक"] = "take", ["टेकिंग"] = "taking", ["गिव"] = "give", ["गिविंग"] = "giving",
        ["गोइंग"] = "going", ["कमिंग"] = "coming", ["लुकिंग"] = "looking", ["लुक"] = "look", ["फाइंड"] = "find", ["शो"] = "show",
        ["टेल"] = "tell", ["आस्क"] = "ask", ["कीप"] = "keep", ["लेट्स"] = "let's", ["राइट"] = "right", ["रॉन्ग"] = "wrong",
        ["ट्रू"] = "true", ["फॉल्स"] = "false", ["फ़ॉल्स"] = "false", ["ऑल"] = "all", ["अदर"] = "other", ["अनदर"] = "another",
        ["मेनी"] = "many", ["मोस्ट"] = "most", ["मोर"] = "more", ["लेस"] = "less", ["वैरी"] = "very", ["वेरी"] = "very", ["क्वाइट"] = "quite",
        ["जस्ट"] = "just", ["ओनली"] = "only", ["ईवन"] = "even", ["स्टिल"] = "still", ["नेवर"] = "never", ["ऑफन"] = "often",
        ["हेयर"] = "here", ["देयर"] = "there", ["व्हेयर"] = "where", ["व्हेन"] = "when", ["व्हाई"] = "why", ["व्हाट"] = "what", ["व्हिच"] = "which",
        ["प्रॉपरली"] = "properly", ["टेक"] = "take", ["एवरी"] = "every", ["थिंग"] = "thing", ["थिंग्स"] = "things"
    };

    private static readonly Dictionary<string, string> Consonants = new(StringComparer.Ordinal)
    {
        ["क"] = "k", ["ख"] = "kh", ["ग"] = "g", ["घ"] = "gh", ["ङ"] = "n",
        ["च"] = "ch", ["छ"] = "chh", ["ज"] = "j", ["झ"] = "jh", ["ञ"] = "n",
        ["ट"] = "t", ["ठ"] = "th", ["ड"] = "d", ["ढ"] = "dh", ["ण"] = "n",
        ["त"] = "t", ["थ"] = "th", ["द"] = "d", ["ध"] = "dh", ["न"] = "n",
        ["प"] = "p", ["फ"] = "ph", ["ब"] = "b", ["भ"] = "bh", ["म"] = "m",
        ["य"] = "y", ["र"] = "r", ["ल"] = "l", ["व"] = "v",
        ["श"] = "sh", ["ष"] = "sh", ["स"] = "s", ["ह"] = "h",
        ["क़"] = "q", ["ख़"] = "kh", ["ग़"] = "gh", ["ज़"] = "z",
        ["ड़"] = "d", ["ढ़"] = "rh", ["फ़"] = "f", ["य़"] = "y",
        ["ळ"] = "l"
    };

    private static readonly Dictionary<char, string> IndependentVowels = new()
    {
        ['अ'] = "a", ['आ'] = "aa", ['इ'] = "i", ['ई'] = "ee",
        ['उ'] = "u", ['ऊ'] = "oo", ['ऋ'] = "ri",
        ['ए'] = "e", ['ऐ'] = "ai", ['ओ'] = "o", ['औ'] = "au",
        ['ऑ'] = "o", ['ऍ'] = "e"
    };

    private static readonly Dictionary<char, string> Matras = new()
    {
        ['ा'] = "aa", ['ि'] = "i", ['ी'] = "ee",
        ['ु'] = "u", ['ू'] = "oo", ['ृ'] = "ri",
        ['े'] = "e", ['ै'] = "ai", ['ो'] = "o", ['ौ'] = "au",
        ['ॉ'] = "o", ['ॅ'] = "e"
    };

    // A shaping joiner inside a conjunct is part of the same word. Digits form
    // a separate span so an adjacent number cannot defeat a whole-word lookup.
    [GeneratedRegex(@"[\u0900-\u0963\u0970-\u097F]+(?:[\u200C\u200D]+[\u0900-\u0963\u0970-\u097F]+)*|[०-९]+", RegexOptions.Compiled)]
    private static partial Regex DevanagariSpanRegex();

    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}]+(?:['’\-][\p{L}\p{M}\p{Nd}]+)*", RegexOptions.Compiled)]
    private static partial Regex WordTokenRegex();

    private static readonly HashSet<string> EnglishPronounIContextWords = new(StringComparer.Ordinal)
    {
        "इफ", "विल", "वुड", "कैन", "कुड", "शुड", "हैव", "हैड", "एम", "वॉज़", "वाज़",
        "थिंक", "टॉक", "फील", "वॉन्ट", "नीड", "गॉट", "नो", "डोंट", "डिड", "डिडंट", "कांट"
    };

    public static bool ContainsDevanagari(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (c is >= '\u0900' and <= '\u097F')
            {
                return true;
            }
        }

        return false;
    }

    public static string ToRomanHinglish(string? text) => ToRomanHinglish(text, englishDraft: null);

    /// <summary>
    /// Converts Devanagari spans to Roman Hinglish, optionally aligning English loanwords
    /// and unattested phonetic Devanagari spellings against an alternate English hearing.
    /// </summary>
    public static string ToRomanHinglish(string? text, string? englishDraft)
    {
        if (string.IsNullOrWhiteSpace(text) || !ContainsDevanagari(text))
        {
            return text ?? string.Empty;
        }

        string[]? englishTokens = string.IsNullOrWhiteSpace(englishDraft)
            ? null
            : WordTokenRegex().Matches(englishDraft).Select(m => m.Value).ToArray();
        int searchFrom = 0;

        var devaMatches = DevanagariSpanRegex().Matches(text);
        var normalizedTokens = new string[devaMatches.Count];
        for (int i = 0; i < devaMatches.Count; i++)
        {
            normalizedTokens[i] = NormalizeToken(devaMatches[i].Value);
        }

        int matchIndex = 0;
        string converted = DevanagariSpanRegex().Replace(text, m =>
        {
            int idx = matchIndex++;
            if (IsEnglishPronounIAt(normalizedTokens, idx))
            {
                if (englishTokens is not null) TryAdvanceCursor("I", englishTokens, ref searchFrom);
                return "I";
            }
            return TransliterateTokenWithAlignment(m.Value, englishTokens, ref searchFrom);
        });
        converted = converted.Replace("॥", ".").Replace("।", ".");
        return converted;
    }

    private static readonly Lazy<HashSet<string>> RomanWords = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string w in CommonWords.Values)
        {
            foreach (string part in w.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                set.Add(part);
            }
        }
        foreach (string w in AttestedSpellings.Value.Values)
        {
            set.Add(w);
        }
        return set;
    });

    internal static bool IsKnownRomanWord(string word) => RomanWords.Value.Contains(word);

    private static bool IsEnglishPronounIAt(string[] normalizedTokens, int index)
    {
        if (normalizedTokens[index] != "आई") return false;
        bool prevEn = index > 0 && EnglishPronounIContextWords.Contains(normalizedTokens[index - 1]);
        bool nextEn = index + 1 < normalizedTokens.Length && EnglishPronounIContextWords.Contains(normalizedTokens[index + 1]);
        return prevEn || nextEn;
    }

    internal static DevanagariAnalysis AnalyzeDevanagari(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return default;
        int total = 0, nativeHindi = 0, strictHindi = 0, englishLoan = 0, unattested = 0;

        var matches = DevanagariSpanRegex().Matches(text);
        var tokens = new string[matches.Count];
        for (int i = 0; i < matches.Count; i++)
        {
            tokens[i] = NormalizeToken(matches[i].Value);
        }

        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i];
            if (token.Length == 0 || !char.IsLetter(token[0])) continue;
            total++;

            if (IsEnglishPronounIAt(tokens, i))
            {
                englishLoan++;
            }
            else if (CommonWords.TryGetValue(token, out string? commonRoman))
            {
                nativeHindi++;
                if (!WindowsEnglishSpelling.IsEnglishWordValid(commonRoman))
                {
                    strictHindi++;
                }
            }
            else if (EnglishLoanwords.ContainsKey(token))
            {
                englishLoan++;
            }
            else if (AttestedSpellings.Value.TryGetValue(token, out string? tsvRoman))
            {
                // If TSV stores a Latin word that is valid English and carries loanword orthography,
                // treat it as English loanword for language-mix estimation; otherwise native Hindi.
                if ((token.Contains('ॉ') || token.Contains('ॅ')) && WindowsEnglishSpelling.IsEnglishWordValid(tsvRoman))
                {
                    englishLoan++;
                }
                else
                {
                    nativeHindi++;
                    if (!WindowsEnglishSpelling.IsEnglishWordValid(tsvRoman))
                    {
                        strictHindi++;
                    }
                }
            }
            else if (TryResolveAsEnglishLoanword(token, out _))
            {
                englishLoan++;
            }
            else if (WindowsEnglishSpelling.TryCheckHindiWord(token, out bool validHindi) && validHindi)
            {
                nativeHindi++;
                string roman = TransliterateByRules(token);
                if (!WindowsEnglishSpelling.IsEnglishWordValid(roman))
                {
                    strictHindi++;
                }
            }
            else
            {
                unattested++;
            }
        }

        return new DevanagariAnalysis(total, nativeHindi, strictHindi, englishLoan, unattested);
    }

    internal static bool HasUnattestedWordRun(string text)
    {
        int run = 0;
        int previousEnd = 0;
        foreach (Match match in DevanagariSpanRegex().Matches(text))
        {
            if (!text.AsSpan(previousEnd, match.Index - previousEnd).IsWhiteSpace()) run = 0;
            previousEnd = match.Index + match.Length;
            string token = NormalizeToken(match.Value);
            if (!char.IsLetter(token[0]) || IsAttested(token))
                run = 0;
            else if (++run >= 3)
                return true;
        }
        return false;
    }

    private static bool IsAttested(string token) =>
        CommonWords.ContainsKey(token) || EnglishLoanwords.ContainsKey(token) || AttestedSpellings.Value.ContainsKey(token);

    internal sealed record EnglishEnding(Match LastWord, string[] Anchors);

    internal static EnglishEnding? FindUncertainEnglishEnding(string text)
    {
        if (text.Any(c => char.IsLetter(c) && c is not (>= '\u0900' and <= '\u097F'))) return null;
        var words = DevanagariSpanRegex().Matches(text);
        if (words.Count < 4) return null;

        Match last = words[^1];
        if (!char.IsLetter(last.Value[0]) || IsAttested(NormalizeToken(last.Value)) ||
            text.AsSpan(last.Index + last.Length).IndexOfAnyExcept(" ।॥.!?,…".AsSpan()) >= 0)
            return null;

        var anchors = new List<string>();
        int nextStart = last.Index;
        for (int i = words.Count - 2; i >= 0; i--)
        {
            Match word = words[i];
            if (!text.AsSpan(word.Index + word.Length, nextStart - word.Index - word.Length).IsWhiteSpace() ||
                !EnglishLoanwords.TryGetValue(NormalizeToken(word.Value), out string? loanword)) break;
            anchors.Add(loanword);
            nextStart = word.Index;
        }
        // A Hindi prefix and two distinct consecutive loanwords establish the switch to English.
        if (anchors.Count is < 2 or > 6 || anchors.Count + 1 >= words.Count || anchors.Distinct().Count() < 2)
            return null;
        anchors.Reverse();
        return new(last, anchors.ToArray());
    }

    internal static string RecoverEnglishEnding(string primary, EnglishEnding ending, string english)
    {
        var words = WordTokenRegex().Matches(english);
        int suffix = words.Count - ending.Anchors.Length - 1;
        if (suffix < 0) return primary;
        for (int i = 0; i <= suffix; i++)
        {
            bool aligned = ending.Anchors.Select((anchor, offset) =>
                anchor.Equals(words[i + offset].Value, StringComparison.OrdinalIgnoreCase)).All(equal => equal);
            if (aligned != (i == suffix)) return primary;
        }

        string replacement = words[^1].Value;
        string hearing = TransliterateToken(ending.LastWord.Value);
        if (hearing.Length == 0 || !replacement.All(char.IsAsciiLetter) ||
            char.ToLowerInvariant(replacement[0]) != char.ToLowerInvariant(hearing[0]) ||
            Math.Abs(replacement.Length - hearing.Length) > 4) return primary;

        // Preserve all original words and punctuation except the one aligned uncertain spelling.
        return primary[..ending.LastWord.Index] + replacement + primary[(ending.LastWord.Index + ending.LastWord.Length)..];
    }

    private static string NormalizeToken(string token) =>
        token.Normalize(NormalizationForm.FormC).Replace("\u200C", "").Replace("\u200D", "");

    private static string TransliterateTokenWithAlignment(string rawToken, string[]? englishTokens, ref int searchFrom)
    {
        string token = NormalizeToken(rawToken);
        if (token.Length == 0) return string.Empty;

        if (CommonWords.TryGetValue(token, out string? native))
        {
            // Advance alignment cursor if the alternate English draft happens to share an anchor.
            if (englishTokens is not null)
            {
                TryAdvanceCursor(native, englishTokens, ref searchFrom);
            }
            return native;
        }

        if (EnglishLoanwords.TryGetValue(token, out string? loanword))
        {
            if (englishTokens is not null)
            {
                // Allow exact or inflected/cased match from the English draft (e.g. "Groq", "TypeFlow").
                if (TryFindAlignedEnglishToken(loanword, englishTokens, ref searchFrom, out string? aligned))
                {
                    return aligned;
                }
            }
            return loanword;
        }

        if (token.All(c => c is >= '०' and <= '९'))
        {
            return new string(token.Select(c => (char)('0' + (c - '०'))).ToArray());
        }

        if (AttestedSpellings.Value.TryGetValue(token, out string? attested))
        {
            if (englishTokens is not null &&
                (token.Contains('ॉ') || token.Contains('ॅ')) &&
                TryFindAlignedEnglishToken(attested, englishTokens, ref searchFrom, out string? aligned))
            {
                return aligned;
            }

            if ((token.Contains('ॉ') || token.Contains('ॅ')) &&
                !WindowsEnglishSpelling.IsEnglishWordValid(attested) &&
                WindowsEnglishSpelling.TrySuggestEnglishCorrection(attested) is { } fixedLoan)
            {
                return fixedLoan;
            }

            return attested;
        }

        string ruleRoman = TransliterateByRules(token);
        if (englishTokens is not null && TryFindAlignedEnglishToken(ruleRoman, englishTokens, ref searchFrom, out string? alignedUnknown))
        {
            return alignedUnknown;
        }

        if (TryResolveAsEnglishLoanword(token, ruleRoman, out string? resolvedEnglish))
        {
            return resolvedEnglish;
        }

        return ruleRoman;
    }

    private static string TransliterateToken(string token)
    {
        int unused = 0;
        return TransliterateTokenWithAlignment(token, null, ref unused);
    }

    private static void TryAdvanceCursor(string roman, string[] englishTokens, ref int searchFrom)
    {
        string skel = WindowsEnglishSpelling.ComputePhoneticSkeleton(roman);
        if (skel.Length == 0) return;
        int limit = Math.Min(englishTokens.Length, searchFrom + 5);
        for (int i = searchFrom; i < limit; i++)
        {
            if (string.Equals(englishTokens[i], roman, StringComparison.OrdinalIgnoreCase) ||
                WindowsEnglishSpelling.ComputePhoneticSkeleton(englishTokens[i]) == skel)
            {
                searchFrom = i + 1;
                return;
            }
        }
    }

    private static bool TryFindAlignedEnglishToken(string roman, string[] englishTokens, ref int searchFrom, out string aligned)
    {
        aligned = string.Empty;
        string targetSkel = WindowsEnglishSpelling.ComputePhoneticSkeleton(roman);
        if (targetSkel.Length == 0) return false;

        int limit = Math.Min(englishTokens.Length, searchFrom + 8);
        for (int i = searchFrom; i < limit; i++)
        {
            string cand = englishTokens[i];
            if (!cand.All(c => char.IsAsciiLetter(c) || c is '\'' or '’' or '-')) continue;
            string candClean = cand.Trim('\'', '’', '-');
            if (candClean.Length == 0) continue;

            if (string.Equals(candClean, roman, StringComparison.OrdinalIgnoreCase))
            {
                searchFrom = i + 1;
                aligned = cand;
                return true;
            }

            string candSkel = WindowsEnglishSpelling.ComputePhoneticSkeleton(candClean);
            if (candSkel == targetSkel &&
                (WindowsEnglishSpelling.IsEnglishWordValid(candClean) || candClean.Skip(1).Any(char.IsUpper)))
            {
                searchFrom = i + 1;
                aligned = cand;
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveAsEnglishLoanword(string devanagariToken, out string resolvedEnglish)
    {
        string ruleRoman = TransliterateByRules(devanagariToken);
        return TryResolveAsEnglishLoanword(devanagariToken, ruleRoman, out resolvedEnglish);
    }

    private static bool TryResolveAsEnglishLoanword(string devanagariToken, string ruleRoman, out string resolvedEnglish)
    {
        resolvedEnglish = string.Empty;
        if (ruleRoman.Length < 4) return false;

        bool hasLoanMarker = devanagariToken.Contains('ॉ') || devanagariToken.Contains('ॅ') ||
                             devanagariToken.Contains("फ\u093C", StringComparison.Ordinal) ||
                             devanagariToken.Contains("ज\u093C", StringComparison.Ordinal) ||
                             ruleRoman.EndsWith("shan", StringComparison.Ordinal) ||
                             ruleRoman.EndsWith("shon", StringComparison.Ordinal) ||
                             ruleRoman.EndsWith("ment", StringComparison.Ordinal) ||
                             ruleRoman.EndsWith("ing", StringComparison.Ordinal);

        bool hiKnown = WindowsEnglishSpelling.TryCheckHindiWord(devanagariToken, out bool isValidHindi) && isValidHindi;
        if (hiKnown && !hasLoanMarker)
        {
            return false;
        }

        if (!hasLoanMarker && !WindowsEnglishSpelling.TryCheckHindiWord(devanagariToken, out _))
        {
            // When Windows hi-IN spellchecker is unavailable, only recover unambiguous
            // multi-syllable English phonetic shapes so native Hindi words stay safe.
            if (ruleRoman.Length < 5) return false;
        }

        string? match = WindowsEnglishSpelling.TryResolvePhoneticEnglishFromRoman(ruleRoman);
        if (string.IsNullOrEmpty(match)) return false;

        resolvedEnglish = match;
        return true;
    }

    private static string TransliterateByRules(string token)
    {
        var sb = new StringBuilder(token.Length * 2);
        int len = token.Length;

        for (int i = 0; i < len; i++)
        {
            char c = token[i];

            if (IndependentVowels.TryGetValue(c, out string? indVowel))
            {
                sb.Append(indVowel);
                continue;
            }

            if (c is 'ं' or 'ँ')
            {
                bool beforeLabial = i + 1 < len && token[i + 1] is 'प' or 'फ' or 'ब' or 'भ' or 'म';
                sb.Append(beforeLabial ? 'm' : 'n');
                continue;
            }

            if (c == 'ः')
            {
                sb.Append('h');
                continue;
            }

            // Consonant (possibly + nukta \u093C)
            string baseKey = c.ToString();
            if (i + 1 < len && token[i + 1] == '\u093C')
            {
                string withNukta = baseKey + '\u093C';
                if (Consonants.ContainsKey(withNukta))
                {
                    baseKey = withNukta;
                    i++;
                }
            }

            if (!Consonants.TryGetValue(baseKey, out string? romConsonant))
            {
                continue;
            }

            // Common conjuncts
            if (baseKey == "क" && i + 2 < len && token[i + 1] == '्' && token[i + 2] == 'ष')
            {
                romConsonant = "ksh";
                i += 2;
            }
            else if (baseKey == "ज" && i + 2 < len && token[i + 1] == '्' && token[i + 2] == 'ञ')
            {
                romConsonant = "gy";
                i += 2;
            }

            bool followsVowel = sb.Length > 0 && sb[^1] is 'a' or 'e' or 'i' or 'o' or 'u';
            sb.Append(romConsonant);

            // Check following halant or matra
            if (i + 1 < len && token[i + 1] == '\u094D')
            {
                i++; // virama suppresses inherent 'a'
                continue;
            }

            if (i + 1 < len && Matras.TryGetValue(token[i + 1], out string? matra))
            {
                i++;
                // Everyday Roman Hindi uses -a and -i in word endings such
                // as karna and karti, even though the written vowels are long.
                bool atWordEnd = i == len - 1 || (i == len - 2 && token[len - 1] is 'ं' or 'ँ');
                sb.Append(atWordEnd ? matra switch { "aa" => "a", "ee" => "i", _ => matra } : matra);
                continue;
            }

            // Suppress a stem-final schwa before common Hindi verb endings,
            // e.g. चमकते -> chamakte. A stem with no earlier vowel keeps it
            // (the first consonant of बना still needs its "a").
            if (followsVowel && IsVerbEnding(token.AsSpan(i + 1))) continue;

            // Clusters such as स्त and ख्त also lose the final schwa. Retain
            // the conventional -tra/-tya endings in words like मित्र and सत्य.
            bool finalGlideCluster = i >= 2 && token[i - 1] == '्' && token[i] is 'र' or 'य';
            if (i < len - 1 || finalGlideCluster)
            {
                sb.Append('a');
            }
        }

        return sb.ToString();
    }

    private static bool IsVerbEnding(ReadOnlySpan<char> suffix) =>
        suffix.Length == 2 && (suffix[0] is 'न' or 'त' && suffix[1] is 'ा' or 'ी' or 'े' || suffix.SequenceEqual("कर"));
}
