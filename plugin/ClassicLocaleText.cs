internal static class ClassicLocaleText
{
    internal static string Correct(string cardId, string locale, string text)
    {
        if (text == null) return null;
        switch (cardId)
        {
            case "VAN_EX1_320":
                return text.Replace("$3", "$2");
            case "VAN_EX1_536":
                if (locale == "ruRU") return text.Replace("ваш <b>", "<b>");
                if (locale == "zhTW") return text.Replace("友方的<b>", "<b>");
                break;
            case "VAN_EX1_549":
                if (locale == "ruRU") return text.Replace("Ваш зверь", "Зверь");
                if (locale == "jaJP") return text.Replace("味方の獣", "獣");
                if (locale == "zhTW") return text.Replace("友方野獸", "野獸");
                break;
            case "VAN_CS2_233":
                if (locale == "jaJP") return text.Replace("敵のミニオン", "敵");
                break;
        }
        return text;
    }
}
