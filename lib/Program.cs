using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml.Linq;

namespace MinimalLineReader
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ReaderForm());
        }
    }

    internal sealed class ReaderForm : Form
    {
        private const int HorizontalPadding = 3;
        private const int VerticalPadding = 3;
        private const int FixedWindowWidth = 466;
        private const int FixedWindowHeight = 32;
        private static readonly string AppDataDirectory = Path.Combine(Application.StartupPath, "lib");
        private static readonly string ProgressFilePath = Path.Combine(AppDataDirectory, "reader-progress.dat");
        private static readonly string AppIconPath = Path.Combine(AppDataDirectory, "app.ico");

        private readonly ReaderTextControl lineLabel;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem openItem;
        private readonly ToolStripMenuItem findItem;
        private readonly ToolStripMenuItem resetItem;
        private readonly ToolStripMenuItem exitItem;
        private readonly ToolStripMenuItem tocItem;

        private readonly Dictionary<string, int> progressByPath;
        private readonly List<string> sourceLines = new List<string>();
        private readonly List<DisplaySegment> displaySegments = new List<DisplaySegment>();
        private int currentIndex;
        private Point dragStart;
        private bool isHoveringText;
        private string currentFilePath;

        private static readonly Regex ChapterPattern = new Regex(
            @"^(第[一二三四五六七八九十百千万零\d]+[章节卷部篇集])" +
            @"|^(序章|楔子|前言|引子|引言|序言|代序|自序)" +
            @"|^(尾声|后记|终章|结局|番外|外传|附录|感言|完本感言|完结感言)" +
            @"|^(Chapter|Part|Volume)\s+\d+" +
            @"|^([#◎◆]{1,3}\s*\S)" +
            @"|^第[一二三四五六七八九十百千万零\d]+[节课讲]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public ReaderForm()
        {
            Font textFont;

            try
            {
                textFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Regular, GraphicsUnit.Point);
            }
            catch
            {
                textFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 15f, FontStyle.Regular, GraphicsUnit.Point);
            }

            progressByPath = LoadProgress();

            Text = "TXT";
            ClientSize = new Size(FixedWindowWidth, FixedWindowHeight);
            MinimumSize = new Size(FixedWindowWidth, FixedWindowHeight);
            MaximumSize = new Size(FixedWindowWidth, FixedWindowHeight);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(12, 12, 12);
            ForeColor = Color.White;
            FormBorderStyle = FormBorderStyle.None;
            KeyPreview = true;
            DoubleBuffered = true;
            ShowInTaskbar = true;
            LoadWindowIcon();

            lineLabel = new ReaderTextControl
            {
                Dock = DockStyle.Fill,
                Font = textFont,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(12, 12, 12),
                Padding = new Padding(HorizontalPadding, VerticalPadding, HorizontalPadding, VerticalPadding),
                DisplayText = " "
            };

            menu = new ContextMenuStrip
            {
                ShowImageMargin = false
            };
            openItem = new ToolStripMenuItem("\u6253\u5f00\u6587\u4ef6");
            findItem = new ToolStripMenuItem("\u67e5\u627e\u5e76\u8df3\u8f6c");
            tocItem = new ToolStripMenuItem("\u76ee\u5f55\u8df3\u8f6c");
            resetItem = new ToolStripMenuItem("\u56de\u5230\u7b2c\u4e00\u884c");
            exitItem = new ToolStripMenuItem("\u9000\u51fa");

            openItem.Click += delegate { OpenTextFile(); };
            findItem.Click += delegate { FindAndJump(); };
            tocItem.Click += delegate { TableOfContentsJump(); };
            resetItem.Click += delegate
            {
                currentIndex = 0;
                SaveCurrentProgress();
                RenderLine();
            };
            exitItem.Click += delegate { Close(); };

            menu.Items.Add(openItem);
            menu.Items.Add(findItem);
            menu.Items.Add(tocItem);
            menu.Items.Add(resetItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            Controls.Add(lineLabel);
            ContextMenuStrip = menu;

            KeyDown += OnReaderKeyDown;
            MouseDown += BeginDrag;
            MouseMove += DragWindow;
            lineLabel.MouseDown += BeginDrag;
            lineLabel.MouseMove += DragWindow;
            lineLabel.MouseUp += EndDrag;
            lineLabel.MouseEnter += OnTextMouseEnter;
            lineLabel.MouseLeave += OnTextMouseLeave;
            MouseUp += EndDrag;

            RenderLine();
        }

        private void OpenTextFile()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "\u6253\u5f00\u6587\u4ef6";
                dialog.Filter = "TXT / EPUB (*.txt;*.epub)|*.txt;*.epub|\u6587\u672c\u6587\u4ef6 (*.txt)|*.txt|EPUB \u7535\u5b50\u4e66 (*.epub)|*.epub|\u6240\u6709\u6587\u4ef6 (*.*)|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    currentFilePath = Path.GetFullPath(dialog.FileName);
                    var content = ReadReadableContent(currentFilePath);
                    sourceLines.Clear();
                    sourceLines.AddRange(content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
                    RebuildDisplaySegments();
                    currentIndex = GetSavedProgress(currentFilePath);
                    RenderLine();
                    UpdateTitle(currentFilePath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "\u6253\u5f00\u6587\u4ef6\u5931\u8d25\uff1a\n" + ex.Message, "\u9519\u8bef", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void UpdateTitle(string path)
        {
            Text = "TXT";
        }

        private void FindAndJump()
        {
            if (sourceLines.Count == 0)
            {
                MessageBox.Show(this, "\u8bf7\u5148\u6253\u5f00\u6587\u4ef6\u3002", "\u63d0\u793a", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var inputForm = new FindInputForm())
            {
                if (inputForm.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                var keyword = inputForm.Keyword.Trim();
                if (keyword.Length == 0)
                {
                    return;
                }

                var matches = sourceLines
                    .Select((line, index) => new LineMatch(index, line))
                    .Where(match => match.Text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();

                if (matches.Count == 0)
                {
                    MessageBox.Show(this, "\u672a\u627e\u5230\u5305\u542b\u8be5\u5173\u952e\u5b57\u7684\u884c\u3002", "\u67e5\u627e", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (matches.Count == 1)
                {
                    JumpToSourceLine(matches[0].Index);
                    SaveCurrentProgress();
                    RenderLine();
                    return;
                }

                using (var resultForm = new FindResultsForm(matches))
                {
                    if (resultForm.ShowDialog(this) == DialogResult.OK)
                    {
                        JumpToSourceLine(resultForm.SelectedLineIndex);
                        SaveCurrentProgress();
                        RenderLine();
                    }
                }
            }
        }

        private void TableOfContentsJump()
        {
            if (sourceLines.Count == 0)
            {
                MessageBox.Show(this, "请先打开文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var chapters = DetectChapters();
            if (chapters.Count == 0)
            {
                MessageBox.Show(this, "未能识别到目录。", "目录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (chapters.Count == 1)
            {
                JumpToSourceLine(chapters[0].Index);
                SaveCurrentProgress();
                RenderLine();
                return;
            }

            var currentSourceLine = displaySegments.Count > 0 && currentIndex >= 0 && currentIndex < displaySegments.Count
                ? displaySegments[currentIndex].SourceLineIndex
                : 0;
            var currentChapterIndex = chapters.FindLastIndex(c => c.Index <= currentSourceLine);
            if (currentChapterIndex < 0)
            {
                currentChapterIndex = 0;
            }

            using (var resultForm = new FindResultsForm(chapters, "选择要跳转的章节", currentChapterIndex))
            {
                if (resultForm.ShowDialog(this) == DialogResult.OK)
                {
                    JumpToSourceLine(resultForm.SelectedLineIndex);
                    SaveCurrentProgress();
                    RenderLine();
                }
            }
        }

        private List<LineMatch> DetectChapters()
        {
            return sourceLines
                .Select((line, index) => new { line, index })
                .Where(x => ChapterPattern.IsMatch(x.line.Trim()))
                .Select(x => new LineMatch(x.index, x.line.Trim()))
                .ToList();
        }

        private void RenderLine()
        {
            if (!isHoveringText)
            {
                lineLabel.DisplayText = " ";
                return;
            }

            if (displaySegments.Count == 0)
            {
                lineLabel.DisplayText = " ";
                return;
            }

            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            if (currentIndex >= displaySegments.Count)
            {
                currentIndex = displaySegments.Count - 1;
            }

            var currentLine = displaySegments[currentIndex].Text;
            if (string.IsNullOrWhiteSpace(currentLine))
            {
                currentLine = " ";
            }

            lineLabel.DisplayText = currentLine;
        }

        private void StepLine(int offset)
        {
            if (displaySegments.Count == 0)
            {
                return;
            }

            currentIndex += offset;

            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            if (currentIndex >= displaySegments.Count)
            {
                currentIndex = displaySegments.Count - 1;
            }

            SaveCurrentProgress();
            RenderLine();
        }

        private void JumpToSourceLine(int sourceLineIndex)
        {
            var segmentIndex = displaySegments.FindIndex(segment => segment.SourceLineIndex == sourceLineIndex);
            currentIndex = segmentIndex >= 0 ? segmentIndex : 0;
        }

        private void RebuildDisplaySegments()
        {
            displaySegments.Clear();

            var maxTextWidth = FixedWindowWidth - lineLabel.Padding.Horizontal;
            if (maxTextWidth <= 0)
            {
                maxTextWidth = FixedWindowWidth;
            }

            for (var i = 0; i < sourceLines.Count; i++)
            {
                foreach (var piece in WrapLineToSegments(sourceLines[i], maxTextWidth))
                {
                    displaySegments.Add(new DisplaySegment(i, piece));
                }
            }
        }

        private IEnumerable<string> WrapLineToSegments(string text, int maxTextWidth)
        {
            var line = (text ?? string.Empty).Trim();

            if (line.Length == 0)
            {
                yield break;
            }

            var start = 0;
            while (start < line.Length)
            {
                var length = FindFittingLength(line, start, maxTextWidth);
                var segment = line.Substring(start, length).TrimStart();
                if (segment.Length > 0)
                {
                    yield return segment;
                }
                start += length;

                while (start < line.Length && char.IsWhiteSpace(line[start]))
                {
                    start++;
                }
            }
        }

        private int FindFittingLength(string text, int startIndex, int maxTextWidth)
        {
            var low = 1;
            var high = text.Length - startIndex;
            var best = 1;

            while (low <= high)
            {
                var mid = low + ((high - low) / 2);
                var candidate = text.Substring(startIndex, mid);
                var size = lineLabel.MeasureDisplayText(candidate);

                if (size.Width <= maxTextWidth)
                {
                    best = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return best;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.NumPad8)
            {
                StepLine(-1);
                return true;
            }
            if (keyData == Keys.Down || keyData == Keys.NumPad2)
            {
                StepLine(1);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnReaderKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.W)
            {
                StepLine(-1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.S)
            {
                StepLine(1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.O && e.Control)
            {
                OpenTextFile();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F && e.Control)
            {
                FindAndJump();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg == WM_MOUSEWHEEL)
            {
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xffff);
                StepLine(delta > 0 ? -1 : 1);
                return;
            }
            base.WndProc(ref m);
        }

        private void BeginDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            dragStart = e.Location;
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var screenPoint = PointToScreen(e.Location);
            Location = new Point(screenPoint.X - dragStart.X, screenPoint.Y - dragStart.Y);
        }

        private void EndDrag(object sender, MouseEventArgs e)
        {
            dragStart = Point.Empty;
        }

        private void OnTextMouseEnter(object sender, EventArgs e)
        {
            isHoveringText = true;
            RenderLine();
        }

        private void OnTextMouseLeave(object sender, EventArgs e)
        {
            isHoveringText = false;
            RenderLine();
        }

        private int GetSavedProgress(string filePath)
        {
            int savedIndex;

            if (string.IsNullOrEmpty(filePath))
            {
                return 0;
            }

            if (!progressByPath.TryGetValue(filePath, out savedIndex))
            {
                return 0;
            }

            if (savedIndex < 0)
            {
                return 0;
            }

            if (displaySegments.Count == 0)
            {
                return 0;
            }

            return Math.Min(savedIndex, displaySegments.Count - 1);
        }

        private void SaveCurrentProgress()
        {
            if (string.IsNullOrEmpty(currentFilePath) || displaySegments.Count == 0)
            {
                return;
            }

            progressByPath[currentFilePath] = currentIndex;
            SaveProgress(progressByPath);
        }

        private static string ReadAllTextAuto(string path)
        {
            var bytes = File.ReadAllBytes(path);

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }

            if (bytes.Length >= 2)
            {
                if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                {
                    return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
                }

                if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                {
                    return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
                }
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static string ReadReadableContent(string path)
        {
            var extension = Path.GetExtension(path);
            if (string.Equals(extension, ".epub", StringComparison.OrdinalIgnoreCase))
            {
                return ReadEpubText(path);
            }

            return ReadAllTextAuto(path);
        }

        private static string ReadEpubText(string path)
        {
            using (var archive = ZipFile.OpenRead(path))
            {
                var containerEntry = archive.GetEntry("META-INF/container.xml");
                if (containerEntry == null)
                {
                    throw new InvalidDataException("EPUB \u7ed3\u6784\u4e0d\u5b8c\u6574\uff1a\u7f3a\u5c11 META-INF/container.xml");
                }

                var container = XDocument.Parse(ReadZipEntryText(containerEntry));
                var rootFilePath = container
                    .Descendants()
                    .FirstOrDefault(element => element.Name.LocalName == "rootfile")
                    .AttributeValue("full-path");

                if (string.IsNullOrEmpty(rootFilePath))
                {
                    throw new InvalidDataException("EPUB \u7ed3\u6784\u4e0d\u5b8c\u6574\uff1a\u672a\u627e\u5230 OPF \u6587\u4ef6");
                }

                var opfEntry = archive.GetEntry(NormalizeZipPath(rootFilePath));
                if (opfEntry == null)
                {
                    throw new InvalidDataException("EPUB \u7ed3\u6784\u4e0d\u5b8c\u6574\uff1a\u65e0\u6cd5\u8bfb\u53d6 OPF \u6587\u4ef6");
                }

                var opf = XDocument.Parse(ReadZipEntryText(opfEntry));
                var opfBaseDirectory = GetZipDirectory(rootFilePath);
                var manifest = opf
                    .Descendants()
                    .Where(element => element.Name.LocalName == "item")
                    .Where(element => !string.IsNullOrEmpty(element.AttributeValue("id")))
                    .ToDictionary(
                        element => element.AttributeValue("id"),
                        element => element.AttributeValue("href") ?? string.Empty,
                        StringComparer.Ordinal);

                var builder = new StringBuilder();
                var spineItems = opf
                    .Descendants()
                    .Where(element => element.Name.LocalName == "itemref")
                    .Select(element => element.AttributeValue("idref"))
                    .Where(idref => !string.IsNullOrEmpty(idref));

                foreach (var idref in spineItems)
                {
                    string href;
                    if (!manifest.TryGetValue(idref, out href) || string.IsNullOrEmpty(href))
                    {
                        continue;
                    }

                    var entryPath = ResolveZipPath(opfBaseDirectory, href);
                    var contentEntry = archive.GetEntry(entryPath);
                    if (contentEntry == null)
                    {
                        continue;
                    }

                    var chapter = ExtractDocumentText(ReadZipEntryText(contentEntry));
                    if (!string.IsNullOrWhiteSpace(chapter))
                    {
                        builder.AppendLine(chapter);
                    }
                }

                var result = NormalizeBookText(builder.ToString());
                if (string.IsNullOrWhiteSpace(result))
                {
                    throw new InvalidDataException("EPUB \u5185\u5bb9\u4e3a\u7a7a\uff0c\u6216\u6682\u4e0d\u652f\u6301\u8be5 EPUB \u7684\u7ed3\u6784");
                }

                return result;
            }
        }

        private static string ExtractDocumentText(string documentText)
        {
            try
            {
                var document = XDocument.Parse(documentText, LoadOptions.PreserveWhitespace);
                var body = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "body");
                var builder = new StringBuilder();
                AppendNodeText(body ?? document.Root, builder);
                return NormalizeBookText(builder.ToString());
            }
            catch
            {
                return ExtractTextWithRegex(documentText);
            }
        }

        private static void AppendNodeText(XNode node, StringBuilder builder)
        {
            if (node == null)
            {
                return;
            }

            var text = node as XText;
            if (text != null)
            {
                builder.Append(text.Value);
                return;
            }

            var element = node as XElement;
            if (element == null)
            {
                return;
            }

            var name = element.Name.LocalName.ToLowerInvariant();
            if (name == "script" || name == "style" || name == "head")
            {
                return;
            }

            if (name == "br")
            {
                builder.AppendLine();
                return;
            }

            var isBlock = IsBlockElement(name);
            if (isBlock)
            {
                EnsureLineBreak(builder);
            }

            foreach (var child in element.Nodes())
            {
                AppendNodeText(child, builder);
            }

            if (isBlock)
            {
                EnsureLineBreak(builder);
            }
        }

        private static bool IsBlockElement(string name)
        {
            switch (name)
            {
                case "address":
                case "article":
                case "aside":
                case "blockquote":
                case "body":
                case "dd":
                case "div":
                case "dt":
                case "figcaption":
                case "figure":
                case "footer":
                case "h1":
                case "h2":
                case "h3":
                case "h4":
                case "h5":
                case "h6":
                case "header":
                case "li":
                case "main":
                case "nav":
                case "ol":
                case "p":
                case "pre":
                case "section":
                case "table":
                case "tr":
                case "ul":
                    return true;
                default:
                    return false;
            }
        }

        private static string ExtractTextWithRegex(string documentText)
        {
            var text = Regex.Replace(documentText, @"(?is)<(script|style|head)\b.*?</\1>", string.Empty);
            text = Regex.Replace(text, @"(?i)<br\s*/?>", "\n");
            text = Regex.Replace(text, @"(?i)</(p|div|h[1-6]|li|section|article|blockquote|tr|table|ul|ol)>", "\n");
            text = Regex.Replace(text, @"<[^>]+>", string.Empty);
            return NormalizeBookText(WebUtility.HtmlDecode(text));
        }

        private static string NormalizeBookText(string text)
        {
            var lines = (text ?? string.Empty)
                .Replace('\u00a0', ' ')
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n')
                .Select(line => Regex.Replace(line, @"[ \t]+", " ").Trim())
                .Where(line => line.Length > 0);

            return string.Join(Environment.NewLine, lines);
        }

        private static void EnsureLineBreak(StringBuilder builder)
        {
            if (builder.Length == 0)
            {
                return;
            }

            var last = builder[builder.Length - 1];
            if (last != '\n' && last != '\r')
            {
                builder.AppendLine();
            }
        }

        private static string ReadZipEntryText(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        private static string ResolveZipPath(string baseDirectory, string href)
        {
            var cleanHref = (href ?? string.Empty).Split('#')[0].Replace('\\', '/');
            cleanHref = Uri.UnescapeDataString(cleanHref);
            return NormalizeZipPath(string.IsNullOrEmpty(baseDirectory) ? cleanHref : baseDirectory.TrimEnd('/') + "/" + cleanHref);
        }

        private static string NormalizeZipPath(string path)
        {
            var parts = (path ?? string.Empty)
                .Replace('\\', '/')
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var stack = new List<string>();

            foreach (var part in parts)
            {
                if (part == ".")
                {
                    continue;
                }

                if (part == "..")
                {
                    if (stack.Count > 0)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    continue;
                }

                stack.Add(part);
            }

            return string.Join("/", stack.ToArray());
        }

        private static string GetZipDirectory(string path)
        {
            var normalized = NormalizeZipPath(path);
            var index = normalized.LastIndexOf('/');
            return index < 0 ? string.Empty : normalized.Substring(0, index);
        }

        private void LoadWindowIcon()
        {
            try
            {
                if (File.Exists(AppIconPath))
                {
                    Icon = new Icon(AppIconPath);
                }
            }
            catch
            {
            }
        }

        private static Dictionary<string, int> LoadProgress()
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (!File.Exists(ProgressFilePath))
            {
                return result;
            }

            try
            {
                var rows = File.ReadAllLines(ProgressFilePath, Encoding.UTF8);

                foreach (var row in rows)
                {
                    if (string.IsNullOrWhiteSpace(row))
                    {
                        continue;
                    }

                    var parts = row.Split(new[] { '\t' }, 2);
                    if (parts.Length != 2)
                    {
                        continue;
                    }

                    int index;
                    if (!int.TryParse(parts[1], out index))
                    {
                        continue;
                    }

                    var path = DecodePath(parts[0]);
                    if (path.Length == 0)
                    {
                        continue;
                    }

                    result[path] = Math.Max(0, index);
                }
            }
            catch
            {
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            return result;
        }

        private static void SaveProgress(Dictionary<string, int> progress)
        {
            try
            {
                if (!Directory.Exists(AppDataDirectory))
                {
                    Directory.CreateDirectory(AppDataDirectory);
                }

                using (var writer = new StreamWriter(ProgressFilePath, false, Encoding.UTF8))
                {
                    foreach (var entry in progress)
                    {
                        writer.Write(EncodePath(entry.Key));
                        writer.Write('\t');
                        writer.Write(entry.Value);
                        writer.WriteLine();
                    }
                }
            }
            catch
            {
            }
        }

        private static string EncodePath(string path)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(path ?? string.Empty));
        }

        private static string DecodePath(string value)
        {
            try
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? string.Empty));
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    internal sealed class ReaderTextControl : Control
    {
        private string displayText = string.Empty;

        public ReaderTextControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public string DisplayText
        {
            get { return displayText; }
            set
            {
                displayText = value ?? string.Empty;
                Invalidate();
            }
        }

        public Size MeasureDisplayText(string text)
        {
            return TextRenderer.MeasureText(
                text ?? string.Empty,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            e.Graphics.Clear(BackColor);
            var text = string.IsNullOrWhiteSpace(displayText) ? " " : displayText;
            var bounds = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                Font,
                bounds,
                ForeColor,
                BackColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    internal static class XmlExtensions
    {
        public static string AttributeValue(this XElement element, string name)
        {
            if (element == null)
            {
                return string.Empty;
            }

            var attribute = element.Attribute(name);
            return attribute == null ? string.Empty : attribute.Value;
        }
    }

    internal sealed class DisplaySegment
    {
        public DisplaySegment(int sourceLineIndex, string text)
        {
            SourceLineIndex = sourceLineIndex;
            Text = text ?? string.Empty;
        }

        public int SourceLineIndex { get; private set; }
        public string Text { get; private set; }
    }

    internal sealed class LineMatch
    {
        public LineMatch(int index, string text)
        {
            Index = index;
            Text = text ?? string.Empty;
        }

        public int Index { get; private set; }
        public string Text { get; private set; }

        public override string ToString()
        {
            var preview = string.IsNullOrWhiteSpace(Text) ? " " : Text.Trim();
            return string.Format("\u7b2c {0} \u884c: {1}", Index + 1, preview);
        }
    }

    internal sealed class FindInputForm : Form
    {
        private readonly TextBox inputBox;

        public FindInputForm()
        {
            Text = "\u67e5\u627e";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(320, 108);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            var label = new Label
            {
                Left = 12,
                Top = 12,
                Width = 290,
                Text = "\u8f93\u5165\u8981\u67e5\u627e\u7684\u5173\u952e\u5b57"
            };

            inputBox = new TextBox
            {
                Left = 12,
                Top = 36,
                Width = 296
            };

            var okButton = new Button
            {
                Text = "\u786e\u5b9a",
                Left = 152,
                Top = 70,
                Width = 72,
                DialogResult = DialogResult.OK
            };

            var cancelButton = new Button
            {
                Text = "\u53d6\u6d88",
                Left = 236,
                Top = 70,
                Width = 72,
                DialogResult = DialogResult.Cancel
            };

            Controls.Add(label);
            Controls.Add(inputBox);
            Controls.Add(okButton);
            Controls.Add(cancelButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        public string Keyword
        {
            get { return inputBox.Text; }
        }
    }

    internal sealed class FindResultsForm : Form
    {
        private readonly ListBox resultsList;

        public FindResultsForm(List<LineMatch> matches, string title, int selectedIndex)
            : this(matches)
        {
            Text = title;
            if (selectedIndex >= 0 && selectedIndex < resultsList.Items.Count)
            {
                resultsList.SelectedIndex = selectedIndex;
            }
        }

        public FindResultsForm(List<LineMatch> matches, string title)
            : this(matches)
        {
            Text = title;
        }

        public FindResultsForm(List<LineMatch> matches)
        {
            Text = "\u9009\u62e9\u8981\u8df3\u8f6c\u7684\u884c";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(540, 320);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            resultsList = new ListBox
            {
                Left = 12,
                Top = 12,
                Width = 516,
                Height = 258,
                HorizontalScrollbar = true
            };

            foreach (var match in matches)
            {
                resultsList.Items.Add(match);
            }

            if (resultsList.Items.Count > 0)
            {
                resultsList.SelectedIndex = 0;
            }

            resultsList.DoubleClick += delegate
            {
                if (resultsList.SelectedItem != null)
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };

            var okButton = new Button
            {
                Text = "\u8df3\u8f6c",
                Left = 374,
                Top = 282,
                Width = 72,
                DialogResult = DialogResult.OK
            };

            var cancelButton = new Button
            {
                Text = "\u53d6\u6d88",
                Left = 456,
                Top = 282,
                Width = 72,
                DialogResult = DialogResult.Cancel
            };

            Controls.Add(resultsList);
            Controls.Add(okButton);
            Controls.Add(cancelButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        public int SelectedLineIndex
        {
            get
            {
                var selected = resultsList.SelectedItem as LineMatch;
                return selected == null ? 0 : selected.Index;
            }
        }
    }
}
