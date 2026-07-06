using System.Text;

namespace TaskApp_WinUI3.Helpers
{
    public static class VietnameseTextHelper
    {
        public static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                sb.Append(Normalize(c));
            }
            return sb.ToString();
        }

        private static char Normalize(char c)
        {
            int index = _accentedChars.IndexOf(c);
            return index >= 0 ? _baseChars[index] : c;
        }

        private static readonly string _accentedChars =
            "àáảãạăằắẳẵặâầấẩẫậ" +
            "ÀÁẢÃẠĂẰẮẲẴẶÂẦẤẨẪẬ" +
            "đĐ" +
            "èéẻẽẹêềếểễệ" +
            "ÈÉẺẼẸÊỀẾỂỄỆ" +
            "ìíỉĩị" +
            "ÌÍỈĨỊ" +
            "òóỏõọôồốổỗộơờớởỡợ" +
            "ÒÓỎÕỌÔỒỐỔỖỘƠỜỚỞỠỢ" +
            "ùúủũụưừứửữự" +
            "ÙÚỦŨỤƯỪỨỬỮỰ" +
            "ỳýỷỹỵ" +
            "ỲÝỶỸỴ";

        private static readonly string _baseChars =
            "aaaaaaaaaaaaaaaaa" +
            "AAAAAAAAAAAAAAAAA" +
            "dD" +
            "eeeeeeeeeee" +
            "EEEEEEEEEEE" +
            "iiiii" +
            "IIIII" +
            "ooooooooooooooooo" +
            "OOOOOOOOOOOOOOOOO" +
            "uuuuuuuuuuu" +
            "UUUUUUUUUUU" +
            "yyyyy" +
            "YYYYY";
    }
}
