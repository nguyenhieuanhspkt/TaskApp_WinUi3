using Microsoft.Exchange.WebServices.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public interface IEmailAssignmentService
    {
        System.Threading.Tasks.Task<List<EmailAssignment>> CheckNewAssignmentsAsync(
            string currentUserName,
            string currentUserDisplayName);

        List<EmailAssignment> GetUnnoticed();
        EmailAssignment? GetAssignment(string messageId);
        void MarkNoticed(string messageId);
        void MarkTaskCreated(string messageId, string taskFolder);
        void MarkDismissed(string messageId);
    }

    public class EmailAssignmentService : IEmailAssignmentService
    {
        private List<EmailAssignment> _assignments = new();
        private readonly object _lock = new();
        private static readonly string StateDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp");
        private static readonly string StateFile = Path.Combine(StateDir, "email_assignments.json");
        private static readonly string LogPath = Path.Combine(StateDir, "lan_service.log");

        private static void WriteLog(string message)
        {
            try
            {
                string line = $"[{DateTime.Now:HH:mm:ss}] [EmailService] {message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line);
            }
            catch { }
        }

        public static bool HasConfig()
        {
            return !string.IsNullOrEmpty(ConfigLoader.EwsPass) && !string.IsNullOrEmpty(ConfigLoader.EwsUrl);
        }

        private static async System.Threading.Tasks.Task<ExchangeService> CreateExchangeServiceAsync(
            string ewsEmail, string ewsPass, string ewsUrl)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.ServerCertificateValidationCallback = (_, _, _, _) => true;

            if (!Uri.TryCreate(ewsUrl, UriKind.Absolute, out var uri)
                || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                throw new UriFormatException("URL EWS không hợp lệ.");
            }

            // CÁCH 1: Thử bằng NTLM Authentication (3 tham số - khuyên dùng cho Exchange nội bộ)
            if (ewsEmail.Contains("@"))
            {
                var parts = ewsEmail.Split('@');
                string username = parts[0];
                string domain = parts[1];
                string shortDomain = domain.Split('.')[0]; // Ví dụ: "vinhtan4tpp" từ "vinhtan4tpp.evn.vn"

                try
                {
                    var serviceNTLM = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
                    {
                        Credentials = new WebCredentials(username, ewsPass, shortDomain),
                        Url = uri,
                        UseDefaultCredentials = false,
                        Timeout = 10000
                    };
                    await System.Threading.Tasks.Task.Run(() => serviceNTLM.FindItems(WellKnownFolderName.Inbox, new ItemView(1)));
                    WriteLog($"[EWS] Đăng nhập NTLM thành công với Domain rút gọn: user={username}, domain={shortDomain}");
                    return serviceNTLM;
                }
                catch (Exception exNTLM)
                {
                    WriteLog($"[EWS] Đăng nhập NTLM với domain rút gọn thất bại: {exNTLM.Message}. Thử NTLM domain đầy đủ...");
                    try
                    {
                        var serviceNTLM2 = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
                        {
                            Credentials = new WebCredentials(username, ewsPass, domain),
                            Url = uri,
                            UseDefaultCredentials = false,
                            Timeout = 10000
                        };
                        await System.Threading.Tasks.Task.Run(() => serviceNTLM2.FindItems(WellKnownFolderName.Inbox, new ItemView(1)));
                        WriteLog($"[EWS] Đăng nhập NTLM thành công với Domain đầy đủ: user={username}, domain={domain}");
                        return serviceNTLM2;
                    }
                    catch (Exception exNTLM2)
                    {
                        WriteLog($"[EWS] Đăng nhập NTLM với domain đầy đủ thất bại: {exNTLM2.Message}. Chuyển sang thử Basic Auth...");
                    }
                }
            }

            // CÁCH 2: Thử bằng Basic Authentication (Email UPN đầy đủ)
            try
            {
                var serviceBasic = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
                {
                    Credentials = new WebCredentials(ewsEmail, ewsPass),
                    Url = uri,
                    UseDefaultCredentials = false,
                    Timeout = 10000
                };
                await System.Threading.Tasks.Task.Run(() => serviceBasic.FindItems(WellKnownFolderName.Inbox, new ItemView(1)));
                WriteLog($"[EWS] Đăng nhập Basic Auth thành công với UPN: {ewsEmail}");
                return serviceBasic;
            }
            catch (Exception exBasic)
            {
                WriteLog($"[EWS] Đăng nhập Basic Auth thất bại: {exBasic.Message}");

                // CÁCH 3: Thử bằng Basic Auth Short Username
                if (ewsEmail.Contains("@"))
                {
                    string username = ewsEmail.Split('@')[0];
                    var serviceShort = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
                    {
                        Credentials = new WebCredentials(username, ewsPass),
                        Url = uri,
                        UseDefaultCredentials = false,
                        Timeout = 10000
                    };
                    await System.Threading.Tasks.Task.Run(() => serviceShort.FindItems(WellKnownFolderName.Inbox, new ItemView(1)));
                    WriteLog($"[EWS] Đăng nhập Basic Auth thành công với Short Username: {username}");
                    return serviceShort;
                }
                throw;
            }
        }

        public static async System.Threading.Tasks.Task<List<string>> GetSubfoldersAsync(
            string ewsEmail, string ewsPass, string ewsUrl)
        {
            var folders = new List<string>();
            try
            {
                var service = await CreateExchangeServiceAsync(ewsEmail, ewsPass, ewsUrl);
                var folderView = new FolderView(100);
                var results = await System.Threading.Tasks.Task.Run(() =>
                    service.FindFolders(WellKnownFolderName.Inbox, folderView));

                foreach (var folder in results.Folders)
                {
                    if (!string.IsNullOrWhiteSpace(folder.DisplayName))
                        folders.Add(folder.DisplayName);
                }
            }
            catch (Exception ex)
            {
                WriteLog($"Lỗi GetSubfoldersAsync: {ex.Message}");
            }
            return folders;
        }

        public static async System.Threading.Tasks.Task<(bool Success, string Message)> TestConnectionAsync(
            string ewsEmail, string ewsPass, string ewsUrl)
        {
            try
            {
                var service = await CreateExchangeServiceAsync(ewsEmail, ewsPass, ewsUrl);
                var view = new ItemView(1);
                var results = await System.Threading.Tasks.Task.Run(() =>
                    service.FindItems(WellKnownFolderName.Inbox, view));

                WriteLog($"TestConnection: Inbox có {results.TotalCount} email (không filter)");
                return (true, $"✅ Kết nối thành công! Hộp thư đến có {results.TotalCount} email.");
            }
            catch (UriFormatException)
            {
                return (false, "❌ URL EWS không đúng định dạng. VD: https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx");
            }
            catch (Microsoft.Exchange.WebServices.Data.ServiceRequestException ex)
            {
                WriteLog($"TestConnection ServiceRequestException: {ex}");
                return (false, $"❌ Lỗi từ máy chủ Exchange: {ex.Message}");
            }
            catch (System.Net.WebException ex) when (
                ex.Status == System.Net.WebExceptionStatus.ConnectFailure ||
                ex.Status == System.Net.WebExceptionStatus.NameResolutionFailure)
            {
                return (false, "❌ Không thể kết nối tới máy chủ Exchange. Kiểm tra URL hoặc kết nối mạng.");
            }
            catch (System.Net.WebException ex) when (
                ex.Status == System.Net.WebExceptionStatus.Timeout)
            {
                return (false, "❌ Quá thời gian chờ kết nối (10s). Máy chủ Exchange có thể quá tải hoặc không khả dụng.");
            }
            catch (System.Net.WebException ex) when (
                ex.Status == System.Net.WebExceptionStatus.SecureChannelFailure)
            {
                return (false, "❌ Lỗi SSL/TLS. Không thể thiết lập kênh bảo mật với máy chủ Exchange.");
            }
            catch (System.Net.WebException ex)
            {
                WriteLog($"TestConnection WebException: {ex}");
                return (false, $"❌ Lỗi mạng: {ex.Message}");
            }
            catch (Exception ex)
            {
                WriteLog($"TestConnection Exception: {ex}");
                return (false, $"❌ Lỗi không xác định: {ex.Message}");
            }
        }

        public EmailAssignmentService()
        {
            LoadState();
        }

        // ─── Public API ────────────────────────────────────────────

        public async System.Threading.Tasks.Task<List<EmailAssignment>> CheckNewAssignmentsAsync(
            string currentUserName,
            string currentUserDisplayName)
        {
            try
            {
                if (!HasConfig())
                {
                    WriteLog("Thiếu cấu hình EWS trong config → return 0");
                    return new List<EmailAssignment>();
                }

                string ewsEmail = string.IsNullOrEmpty(ConfigLoader.EwsEmail) ? $"{ConfigLoader.CurrentUser}@vinhtan4tpp.evn.vn" : ConfigLoader.EwsEmail;
                string ewsPass = ConfigLoader.EwsPass;
                string ewsUrl = ConfigLoader.EwsUrl;
                string ewsFolder = ConfigLoader.EwsFolder;
                string[] managerEmails = string.IsNullOrEmpty(ConfigLoader.EwsManagerEmails)
                    ? Array.Empty<string>()
                    : ConfigLoader.EwsManagerEmails.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (managerEmails.Length == 0)
                {
                    WriteLog("EWS_MANAGER_EMAILS rỗng trong .env → return 0");
                    return new List<EmailAssignment>();
                }

                WriteLog($"Manager emails: [{string.Join(", ", managerEmails)}] | folder='{(string.IsNullOrEmpty(ewsFolder) ? "Inbox" : ewsFolder)}'");

                var emails = await FetchEmailsAsync(ewsEmail, ewsPass, ewsUrl, managerEmails, ewsFolder?.Trim() ?? "");
                WriteLog($"FetchEmailsAsync trả về {emails.Count} email");

                var detected = ParseAssignments(emails, currentUserName, currentUserDisplayName);

                MergeAndSave(detected);
                return detected;
            }
            catch (Exception ex)
            {
                WriteLog($"LỖI: {ex.Message}");
                return new List<EmailAssignment>();
            }
        }

        public List<EmailAssignment> GetUnnoticed()
        {
            lock (_lock)
            {
                return _assignments.Where(a => !a.IsNoticed && !a.IsDismissed).ToList();
            }
        }

        public void MarkNoticed(string messageId)
        {
            lock (_lock)
            {
                var match = _assignments.FirstOrDefault(a => a.MessageId == messageId);
                if (match != null)
                {
                    match.IsNoticed = true;
                    SaveState();
                }
            }
        }

        public void MarkTaskCreated(string messageId, string taskFolder)
        {
            lock (_lock)
            {
                var match = _assignments.FirstOrDefault(a => a.MessageId == messageId);
                if (match != null)
                {
                    match.IsNoticed = true;
                    match.IsTaskCreated = true;
                    match.TaskFolder = taskFolder;
                    SaveState();
                }
            }
        }

        public void MarkDismissed(string messageId)
        {
            lock (_lock)
            {
                var match = _assignments.FirstOrDefault(a => a.MessageId == messageId);
                if (match != null)
                {
                    match.IsDismissed = true;
                    SaveState();
                }
            }
        }

        public EmailAssignment? GetAssignment(string messageId)
        {
            lock (_lock)
            {
                return _assignments.FirstOrDefault(a => a.MessageId == messageId);
            }
        }

        // ─── EWS Fetch ─────────────────────────────────────────────

        private async System.Threading.Tasks.Task<List<EmailMessage>> FetchEmailsAsync(
            string ewsEmail, string ewsPass, string ewsUrl, string[] managerEmails, string folderName = "")
        {
            var service = await CreateExchangeServiceAsync(ewsEmail, ewsPass, ewsUrl);

            // Xác định folder root (Inbox hoặc subfolder)
            FolderId rootFolderId = WellKnownFolderName.Inbox;
            if (!string.IsNullOrWhiteSpace(folderName))
            {
                try
                {
                    var folderView = new FolderView(1);
                    var subFolders = await System.Threading.Tasks.Task.Run(() =>
                        service.FindFolders(WellKnownFolderName.Inbox,
                            new SearchFilter.IsEqualTo(FolderSchema.DisplayName, folderName),
                            folderView));
                    var found = subFolders.Folders.FirstOrDefault();
                    if (found != null)
                        rootFolderId = found.Id;
                    else
                        WriteLog($"Không tìm thấy subfolder '{folderName}' trong Inbox, fallback về Inbox");
                }
                catch (Exception ex)
                {
                    WriteLog($"Lỗi tìm subfolder '{folderName}': {ex.Message}, fallback về Inbox");
                }
            }

            var searchFilter = new SearchFilter.SearchFilterCollection();
            foreach (var mgr in managerEmails)
            {
                if (!string.IsNullOrWhiteSpace(mgr))
                    searchFilter.Add(new SearchFilter.IsEqualTo(EmailMessageSchema.From, mgr));
            }
            searchFilter.Add(
                new SearchFilter.IsGreaterThanOrEqualTo(
                    ItemSchema.DateTimeReceived, DateTime.Now.AddDays(-5)));

            var view = new ItemView(30) { Offset = 0 };
            view.OrderBy.Add(ItemSchema.DateTimeReceived, SortDirection.Descending);

            var results = await System.Threading.Tasks.Task.Run(() =>
                service.FindItems(rootFolderId, searchFilter, view));

            string folderLabel = string.IsNullOrWhiteSpace(folderName) ? "Inbox" : folderName;
            WriteLog($"EWS search: folder={folderLabel} | manager filters={managerEmails.Length} | returned={results.Items.Count} items, TotalCount={results.TotalCount}");

            var messages = new List<EmailMessage>();
            foreach (Item item in results.Items)
            {
                if (item is EmailMessage msg)
                {
                    msg.Load(new PropertySet(
                        BasePropertySet.IdOnly,
                        ItemSchema.Subject,
                        ItemSchema.Body,
                        ItemSchema.DateTimeReceived,
                        EmailMessageSchema.From,
                        EmailMessageSchema.InternetMessageId,
                        ItemSchema.Attachments));
                    messages.Add(msg);
                }
            }
            return messages;
        }

        // ─── Parse & Detect ────────────────────────────────────────

        private static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var text = Regex.Replace(html, @"<style[^>]*>.*?</style>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<[^>]+>", " ");
            text = Regex.Replace(text, @"\s+", " ");
            text = WebUtility.HtmlDecode(text);
            return text.Trim();
        }

        // Không còn auto-dismiss — user tự quyết
        // private static bool IsAlreadyHasTask(string emailSubject, List<string> taskTitles)
        // {
        //     string clean = Regex.Replace(emailSubject, @"^(Re|FW|Fwd)\s*:\s*", "", RegexOptions.IgnoreCase).Trim();
        //     if (string.IsNullOrEmpty(clean)) return false;
        //     foreach (var title in taskTitles)
        //     {
        //         if (string.IsNullOrEmpty(title)) continue;
        //         if (title.Contains(clean, StringComparison.OrdinalIgnoreCase)) return true;
        //         if (clean.Contains(title, StringComparison.OrdinalIgnoreCase)) return true;
        //     }
        //     return false;
        // }

        private List<EmailAssignment> ParseAssignments(
            List<EmailMessage> emails,
            string currentUserName,
            string currentUserDisplayName)
        {
            var result = new List<EmailAssignment>();

            string[] userNamesToFind;
            if (!string.IsNullOrEmpty(currentUserDisplayName) &&
                !string.Equals(currentUserDisplayName, currentUserName, StringComparison.OrdinalIgnoreCase))
            {
                userNamesToFind = new[] { currentUserName, currentUserDisplayName };
            }
            else
            {
                userNamesToFind = new[] { currentUserName };
            }

            string? privateName = ConfigLoader.GetPrivateNameForUser(currentUserName);
            if (!string.IsNullOrEmpty(privateName))
                userNamesToFind = userNamesToFind.Append(privateName).ToArray();

            foreach (var msg in emails)
            {
                string subject = msg.Subject ?? "";
                string rawBody = msg.Body?.Text ?? "";
                string body = StripHtml(rawBody);
                string fromName = msg.From?.Name ?? "";
                string fromEmail = msg.From?.Address ?? "";
                string messageId = msg.InternetMessageId ?? Guid.NewGuid().ToString();
                string combined = subject + " " + body;

                bool nameMatch = userNamesToFind.Any(n =>
                    !string.IsNullOrEmpty(n) &&
                    combined.Contains(n, StringComparison.OrdinalIgnoreCase));

                string folderHint = ExtractFolderHint(subject);

                string names = string.Join(", ", userNamesToFind.Where(n => !string.IsNullOrEmpty(n)));
                WriteLog($"Email: from={fromEmail} | subject='{Truncate(subject, 80)}' | names=[{names}] | nameMatch={nameMatch} | folderHint='{folderHint}'");

                if (!nameMatch)
                    continue;

                // Không còn auto-dismiss — user tự quyết đã có task hay chưa

                string[] attachmentNames;
                if (msg.Attachments != null && msg.Attachments.Count > 0)
                {
                    attachmentNames = msg.Attachments
                        .Select(a => a.Name ?? "")
                        .Where(n => !string.IsNullOrEmpty(n))
                        .ToArray();
                }
                else
                {
                    attachmentNames = Array.Empty<string>();
                }

                result.Add(new EmailAssignment
                {
                    MessageId = messageId,
                    Subject = Truncate(subject, 200),
                    FromName = fromName,
                    FromEmail = fromEmail,
                    ReceivedAt = msg.DateTimeReceived,
                    BodyPreview = Truncate(body, 300),
                    IsNoticed = false,
                    IsTaskCreated = false,
                    IsDismissed = false,
                    HasAttachments = attachmentNames.Length > 0,
                    AttachmentNames = attachmentNames.ToList(),
                    TaskFolder = string.IsNullOrEmpty(folderHint) ? null : folderHint
                });
            }
            return result;
        }

        private static string ExtractFolderHint(string subject)
        {
            var match = Regex.Match(subject, @"Thẩm\s*định\s*(\d+)", RegexOptions.IgnoreCase);
            if (match.Success)
                return "Thẩm định " + match.Groups[1].Value;

            match = Regex.Match(subject, @"TMBT[-\s]*KT", RegexOptions.IgnoreCase);
            if (match.Success)
                return subject.Trim();

            match = Regex.Match(subject, @"Bổ\s*sung", RegexOptions.IgnoreCase);
            if (match.Success)
                return subject.Length > 50 ? subject[..50] : subject;

            return "";
        }

        // ─── State persistence ─────────────────────────────────────

        private void LoadState()
        {
            try
            {
                if (!Directory.Exists(StateDir))
                    Directory.CreateDirectory(StateDir);

                if (File.Exists(StateFile))
                {
                    string json = File.ReadAllText(StateFile);
                    var list = JsonSerializer.Deserialize<List<EmailAssignment>>(json);
                    if (list != null)
                    {
                        lock (_lock) { _assignments = list; }
                    }
                }
            }
            catch (Exception ex)
            {
                WriteLog($"Lỗi load state: {ex.Message}");
            }
        }

        private void SaveState()
        {
            try
            {
                if (!Directory.Exists(StateDir))
                    Directory.CreateDirectory(StateDir);

                string json;
                lock (_lock)
                {
                    json = JsonSerializer.Serialize(_assignments, new JsonSerializerOptions { WriteIndented = true });
                }
                File.WriteAllText(StateFile, json);
            }
            catch (Exception ex)
            {
                WriteLog($"Lỗi save state: {ex.Message}");
            }
        }

        private void MergeAndSave(List<EmailAssignment> newAssignments)
        {
            lock (_lock)
            {
                var existingIds = new HashSet<string>(_assignments.Select(a => a.MessageId));
                foreach (var assignment in newAssignments)
                {
                    if (!existingIds.Contains(assignment.MessageId))
                    {
                        _assignments.Add(assignment);
                        existingIds.Add(assignment.MessageId);
                    }
                }
                SaveState();
            }
        }

        // ─── Attachments ───────────────────────────────────────────

        public static async System.Threading.Tasks.Task SaveAttachmentsAsync(string messageId, string destFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(ConfigLoader.EwsPass) || string.IsNullOrEmpty(ConfigLoader.EwsUrl))
                    return;

                string ewsEmail = string.IsNullOrEmpty(ConfigLoader.EwsEmail) ? $"{ConfigLoader.CurrentUser}@vinhtan4tpp.evn.vn" : ConfigLoader.EwsEmail;
                var service = await CreateExchangeServiceAsync(ewsEmail, ConfigLoader.EwsPass, ConfigLoader.EwsUrl);

                var view = new ItemView(10);
                var searchFilter = new SearchFilter.IsEqualTo(EmailMessageSchema.InternetMessageId, messageId);
                var results = await System.Threading.Tasks.Task.Run(() =>
                    service.FindItems(WellKnownFolderName.Inbox, searchFilter, view));

                if (results.Items.Count == 0) return;

                var msg = results.Items[0] as EmailMessage;
                if (msg == null) return;

                msg.Load(new PropertySet(BasePropertySet.IdOnly, ItemSchema.Attachments));
                if (msg.Attachments?.Count == 0) return;

                if (!Directory.Exists(destFolder))
                    Directory.CreateDirectory(destFolder);

                foreach (var attachment in msg.Attachments)
                {
                    if (attachment is FileAttachment fileAttachment)
                    {
                        await System.Threading.Tasks.Task.Run(() =>
                            fileAttachment.Load(Path.Combine(destFolder, fileAttachment.Name)));
                        WriteLog($"Đã lưu attachment: {fileAttachment.Name}");
                    }
                }
            }
            catch (Exception ex)
            {
                WriteLog($"Lỗi SaveAttachmentsAsync: {ex.Message}");
            }
        }

        // ─── Helpers ───────────────────────────────────────────────

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
                return value;
            return value[..maxLength] + "...";
        }
    }
}
