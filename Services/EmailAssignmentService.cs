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
            string currentUserDisplayName,
            List<TaskItem> existingTasks);

        List<EmailAssignment> GetUnnoticed();
        void MarkNoticed(string messageId);
        void MarkTaskCreated(string messageId, string taskFolder);
    }

    public class EmailAssignmentService : IEmailAssignmentService
    {
        private List<EmailAssignment> _assignments = new();
        private readonly object _lock = new();
        private static readonly string StateDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp");
        private static readonly string StateFile = Path.Combine(StateDir, "email_assignments.json");
        internal static readonly string EnvPath = Path.Combine(StateDir, ".env");

        public static bool HasConfig()
        {
            if (!File.Exists(EnvPath))
                return false;
            var env = EnvLoader.Load(EnvPath);
            return env.ContainsKey("EWS_EMAIL") && env.ContainsKey("EWS_PASS") && env.ContainsKey("EWS_URL");
        }

        public static async System.Threading.Tasks.Task<(bool Success, string Message)> TestConnectionAsync(
            string ewsEmail, string ewsPass, string ewsUrl)
        {
            try
            {
                ServicePointManager.ServerCertificateValidationCallback += (_, _, _, _) => true;

                var service = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
                {
                    Credentials = new WebCredentials(ewsEmail, ewsPass),
                    Url = new Uri(ewsUrl),
                    UseDefaultCredentials = false
                };

                var view = new ItemView(1);
                var results = await System.Threading.Tasks.Task.Run(() =>
                    service.FindItems(WellKnownFolderName.Inbox, view));

                return (true, $"✅ Kết nối thành công! Hộp thư đến có {results.TotalCount} email.");
            }
            catch (Exception ex)
            {
                return (false, $"❌ Lỗi kết nối: {ex.Message}");
            }
        }

        public EmailAssignmentService()
        {
            LoadState();
        }

        // ─── Public API ────────────────────────────────────────────

        public async System.Threading.Tasks.Task<List<EmailAssignment>> CheckNewAssignmentsAsync(
            string currentUserName,
            string currentUserDisplayName,
            List<TaskItem> existingTasks)
        {
            try
            {
                var env = EnvLoader.Load(EnvPath);
                if (!env.ContainsKey("EWS_EMAIL") || !env.ContainsKey("EWS_PASS") || !env.ContainsKey("EWS_URL"))
                {
                    System.Diagnostics.Debug.WriteLine("[EmailService] Thiếu cấu hình EWS trong .env");
                    return new List<EmailAssignment>();
                }

                string ewsEmail = env["EWS_EMAIL"];
                string ewsPass = env["EWS_PASS"];
                string ewsUrl = env["EWS_URL"];
                string[] managerEmails = env.TryGetValue("EWS_MANAGER_EMAILS", out var managers)
                    ? managers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    : Array.Empty<string>();

                if (managerEmails.Length == 0)
                {
                    System.Diagnostics.Debug.WriteLine("[EmailService] Không có EWS_MANAGER_EMAILS trong .env");
                    return new List<EmailAssignment>();
                }

                var emails = await FetchEmailsAsync(ewsEmail, ewsPass, ewsUrl, managerEmails);
                var detected = ParseAssignments(emails, currentUserName, currentUserDisplayName, existingTasks);

                MergeAndSave(detected);
                return detected;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[EmailService] LỖI: {ex.Message}");
                return new List<EmailAssignment>();
            }
        }

        public List<EmailAssignment> GetUnnoticed()
        {
            lock (_lock)
            {
                return _assignments.Where(a => !a.IsNoticed).ToList();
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

        // ─── EWS Fetch ─────────────────────────────────────────────

        private async System.Threading.Tasks.Task<List<EmailMessage>> FetchEmailsAsync(
            string ewsEmail, string ewsPass, string ewsUrl, string[] managerEmails)
        {
            ServicePointManager.ServerCertificateValidationCallback += (_, _, _, _) => true;

            var service = new ExchangeService(ExchangeVersion.Exchange2013_SP1)
            {
                Credentials = new WebCredentials(ewsEmail, ewsPass),
                Url = new Uri(ewsUrl),
                UseDefaultCredentials = false
            };

            var searchFilter = new SearchFilter.SearchFilterCollection();
            foreach (var mgr in managerEmails)
            {
                if (!string.IsNullOrWhiteSpace(mgr))
                    searchFilter.Add(new SearchFilter.IsEqualTo(EmailMessageSchema.From, mgr));
            }
            searchFilter.Add(
                new SearchFilter.IsGreaterThanOrEqualTo(
                    ItemSchema.DateTimeReceived, DateTime.Now.AddDays(-7)));

            var view = new ItemView(30) { Offset = 0 };
            view.OrderBy.Add(ItemSchema.DateTimeReceived, SortDirection.Descending);

            var results = await System.Threading.Tasks.Task.Run(() =>
                service.FindItems(WellKnownFolderName.Inbox, searchFilter, view));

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
                        EmailMessageSchema.InternetMessageId));
                    messages.Add(msg);
                }
            }
            return messages;
        }

        // ─── Parse & Detect ────────────────────────────────────────

        private List<EmailAssignment> ParseAssignments(
            List<EmailMessage> emails,
            string currentUserName,
            string currentUserDisplayName,
            List<TaskItem> existingTasks)
        {
            var result = new List<EmailAssignment>();
            var existingSubjects = new HashSet<string>(
                existingTasks.Select(t => t.Title ?? ""), StringComparer.OrdinalIgnoreCase);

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
                string body = msg.Body?.Text ?? "";
                string fromName = msg.From?.Name ?? "";
                string fromEmail = msg.From?.Address ?? "";
                string messageId = msg.InternetMessageId ?? Guid.NewGuid().ToString();
                string combined = subject + " " + body;

                bool nameMatch = userNamesToFind.Any(n =>
                    !string.IsNullOrEmpty(n) &&
                    combined.Contains(n, StringComparison.OrdinalIgnoreCase));

                if (!nameMatch)
                    continue;

                string folderHint = ExtractFolderHint(subject);

                bool isDuplicate = IsDuplicate(subject, folderHint, existingSubjects, existingTasks);

                if (isDuplicate)
                    continue;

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

        private static bool IsDuplicate(
            string subject,
            string folderHint,
            HashSet<string> existingSubjects,
            List<TaskItem> existingTasks)
        {
            if (!string.IsNullOrEmpty(folderHint) &&
                existingTasks.Any(t =>
                    string.Equals(t.Folder, folderHint, StringComparison.OrdinalIgnoreCase)))
                return true;

            foreach (var es in existingSubjects)
            {
                if (!string.IsNullOrEmpty(es) && !string.IsNullOrEmpty(subject) &&
                    (es.Contains(subject, StringComparison.OrdinalIgnoreCase) ||
                     subject.Contains(es, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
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
                System.Diagnostics.Debug.WriteLine($"[EmailService] Lỗi load state: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"[EmailService] Lỗi save state: {ex.Message}");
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

        // ─── Helpers ───────────────────────────────────────────────

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
                return value;
            return value[..maxLength] + "...";
        }
    }
}
