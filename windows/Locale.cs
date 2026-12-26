namespace TokenScope;

static class Locale
{
    static volatile bool english;
    public static string Language
    {
        get => english ? "en" : "zh-CN";
        set => english = value == "en";
    }

    public static string Text(string chinese,string translation) => english ? translation : chinese;
}
