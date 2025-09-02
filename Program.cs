using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

record ChatMessage(string Sender, string Text);

class Program
{
    // Android:  12/03/2024, 09:15 - John Doe: Hello 😊
    // iOS:     [12/03/2024, 09:15] John Doe: Hello 😊
    static readonly Regex Android = new(@"^(?<date>\d{1,2}/\d{1,2}/\d{2,4}), (?<time>\d{1,2}:\d{2}(?::\d{2})?(?:\s?(?:AM|PM))?) - (?<sender>[^:]+?): (?<text>.*)$",
        RegexOptions.Compiled);
    static readonly Regex IOS = new(@"^\[(?<date>\d{1,2}/\d{1,2}/\d{2,4}), (?<time>\d{1,2}:\d{2}(?::\d{2})?(?:\s?(?:AM|PM))?)\] (?<sender>[^:]+?): (?<text>.*)$",
        RegexOptions.Compiled);
    static readonly Regex SystemAndroid = new(@"^\d{1,2}/\d{1,2}/\d{2,4}, \d{1,2}:\d{2}(?::\d{2})?(?:\s?(?:AM|PM))? - ", RegexOptions.Compiled);
    static readonly Regex SystemIOS = new(@"^\[\d{1,2}/\d{1,2}/\d{2,4}, \d{1,2}:\d{2}(?::\d{2})?(?:\s?(?:AM|PM))?\] ", RegexOptions.Compiled);

    static void Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: dotnet run -- path/to/WhatsAppChat.txt");
            return;
        }
        Console.OutputEncoding = Encoding.UTF8;

        var messages = ParseChat(args[0]);

        // Aggregate
        var bySender = messages
            .GroupBy(m => m.Sender)
            .Select(g =>
            {
                int msgCount = g.Count();
                int emojiTotal = g.Sum(m => CountEmojis(m.Text));
                double perMsg = msgCount == 0 ? 0 : (double)emojiTotal / msgCount;
                return new { Sender = g.Key, Messages = msgCount, Emojis = emojiTotal, AvgPerMessage = perMsg };
            })
            .OrderByDescending(x => x.Emojis)
            .ToList();

        int overallMessages = messages.Count;
        int overallEmojis = messages.Sum(m => CountEmojis(m.Text));
        double overallAvg = overallMessages == 0 ? 0 : (double)overallEmojis / overallMessages;

        Console.WriteLine("=== Emoji usage per participant ===");
        foreach (var row in bySender)
            Console.WriteLine($"{row.Sender,-25}  messages: {row.Messages,5}  emojis: {row.Emojis,6}  avg/msg: {row.AvgPerMessage:F2}");

        Console.WriteLine();
        Console.WriteLine("=== Overall ===");
        Console.WriteLine($"messages: {overallMessages}");
        Console.WriteLine($"emojis:   {overallEmojis}");
        Console.WriteLine($"avg/msg:  {overallAvg:F2}");
    }

    static List<ChatMessage> ParseChat(string path)
    {
        var messages = new List<ChatMessage>();
        string? currentSender = null;
        StringBuilder currentText = new();

        void Flush()
        {
            if (currentSender != null)
            {
                var text = currentText.ToString().TrimEnd();
                if (!string.IsNullOrEmpty(text))
                    messages.Add(new ChatMessage(currentSender, text));
            }
            currentSender = null;
            currentText.Clear();
        }

        foreach (var raw in File.ReadLines(path, Encoding.UTF8))
        {
            var line = raw.Replace("\uFEFF", ""); // strip BOM if present

            // New message lines
            var a = Android.Match(line);
            var i = a.Success ? null : IOS.Match(line);

            if (a.Success || (i != null && i.Success))
            {
                // Found a sendered message -> flush previous
                Flush();

                var m = a.Success ? a : i!;
                currentSender = m.Groups["sender"].Value.Trim();
                currentText.Append(m.Groups["text"].Value);
                continue;
            }

            // System message (no sender) -> start of new message block but skip it
            if (SystemAndroid.IsMatch(line) || SystemIOS.IsMatch(line))
            {
                Flush();
                // ignore this line (e.g., "Messages to this chat are now encrypted", added/left, <Media omitted>, etc.)
                continue;
            }

            // Continuation of previous message (multi-line)
            if (currentSender != null)
            {
                currentText.AppendLine();
                currentText.Append(line);
            }
        }

        Flush(); // last one
        return messages;
    }

    // Count emojis as grapheme clusters, so "👨‍👩‍👧‍👦" counts as 1.
    static int CountEmojis(string text)
    {
        int count = 0;
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            string element = e.GetTextElement();
            if (IsEmojiGrapheme(element))
                count++;
        }
        return count;
    }

    static bool IsEmojiGrapheme(string element)
    {
        // Heuristic: if *any* rune in the grapheme is in common emoji ranges
        // or it's a keycap/VS16 sequence, treat the whole grapheme as an emoji.
        bool hasVs16 = element.IndexOf('\uFE0F') >= 0; // Variation Selector-16
        bool hasKeycap = element.IndexOf('\u20E3') >= 0; // combining enclosing keycap

        foreach (var rune in element.EnumerateRunes())
        {
            int v = rune.Value;
            if (IsEmojiRune(v))
                return true;
        }
        return hasVs16 || hasKeycap;
    }

    static bool IsEmojiRune(int v) =>
        // Emoticons
        (v >= 0x1F600 && v <= 0x1F64F) ||
        // Misc Symbols and Pictographs
        (v >= 0x1F300 && v <= 0x1F5FF) ||
        // Transport & Map
        (v >= 0x1F680 && v <= 0x1F6FF) ||
        // Supplemental Symbols and Pictographs
        (v >= 0x1F900 && v <= 0x1F9FF) ||
        // Symbols & Pictographs Extended-A
        (v >= 0x1FA70 && v <= 0x1FAFF) ||
        // Regional Indicator Symbols (flags)
        (v >= 0x1F1E6 && v <= 0x1F1FF) ||
        // Misc Symbols
        (v >= 0x2600 && v <= 0x26FF) ||
        // Dingbats
        (v >= 0x2700 && v <= 0x27BF);
}
