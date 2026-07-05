using System;
using System.Collections.Generic;
using TaskApp_WinUI3.Models;
using System.Linq;
namespace TaskApp_WinUI3.Services
{
    /// <summary>
    /// Rule engine: tự động sinh TaskInsight từ nội dung của một CustomStep.
    /// Mỗi rule là một cặp (key, mô tả, hàm kiểm tra).
    /// </summary>
    public class StepInsightService
    {
        // ── Định nghĩa rules ────────────────────────────────────────────────
        private readonly List<InsightRule> _rules;

        public StepInsightService()
        {
            _rules =
            [
                new InsightRule(
            "missing_title",
            "Tiêu đề bước chưa được đặt",
            step => string.IsNullOrWhiteSpace(step.Title),
            0
        ),

        new InsightRule(
            "short_title",
            "Tiêu đề bước quá ngắn (< 5 ký tự)",
            step => !string.IsNullOrWhiteSpace(step.Title)
                    && step.Title.Trim().Length < 5,
            30
        ),

        new InsightRule(
            "no_note",
            "Bước chưa có ghi chú/mô tả chi tiết",
            step => string.IsNullOrWhiteSpace(step.Note),
            50
        ),

        new InsightRule(
            "step_done_no_note",
            "Bước đã hoàn thành nhưng chưa có ghi chú",
            step => step.IsDone && string.IsNullOrWhiteSpace(step.Note),
            40
        ),

        new InsightRule(
            "ok",
            "Bước đầy đủ thông tin",
            step =>
                !string.IsNullOrWhiteSpace(step.Title) &&
                step.Title.Trim().Length >= 5 &&
                !string.IsNullOrWhiteSpace(step.Note),
            100
        ),
    ];
        }

        /// <summary>
        /// Phân tích một step và trả về danh sách Insight được sinh tự động.
        /// Chỉ sinh insight khi rule khớp và chưa có insight cùng rule_key.
        /// </summary>
        public List<TaskInsight> GenerateInsights(CustomStep step)
        {
            var result = new List<TaskInsight>();
            foreach (var rule in _rules)
            {
                // Bỏ qua nếu đã có insight cho rule này
                bool alreadyExists = step.Insights.Exists(i => i.RuleKey == rule.Key);
                if (alreadyExists) continue;

                if (rule.Check(step))
                {
                    result.Add(new TaskInsight
                    {
                        Id = Guid.NewGuid().ToString("N")[..8],
                        Content = rule.Description,
                        Score = rule.Score,
                        RuleKey = rule.Key,
                        CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")
                    });
                }
            }
            return result;
        }

        /// <summary>
        /// Áp dụng insight rules lên toàn bộ rounds của một TaskItem.
        /// Chỉ thêm insights mới, không xóa insights đã có.
        /// </summary>
        public void ApplyToTask(TaskItem task)
        {

            if (task.CustomSteps == null) return;

            foreach (var step in task.CustomSteps)
            {
                var newInsights = GenerateInsights(step);
                step.Insights.AddRange(newInsights);
            }

        }
        // 🔴 NEW: Task-level insight (QUAN TRỌNG NHẤT)
        public TaskInsight GenerateTaskInsight(TaskItem task)
        {
            if (task == null)
                return null;

            var insight = new TaskInsight();

            // ✅ RULE 1: Round - đã gửi chưa nhận
            if (task.Rounds != null && task.Rounds.Count > 0)
            {
                var lastRound = task.Rounds[^1];

                if (!string.IsNullOrEmpty(lastRound.SentDate) &&
                    string.IsNullOrEmpty(lastRound.ReceivedDate))
                {
                    insight.Content = $"Đã gửi ngày {lastRound.SentDate}, đang chờ nhận lại";
                    return insight; // ưu tiên cao → return luôn
                }
            }

            // ✅ RULE 2: Next Step

            if (task.CustomSteps != null && task.CustomSteps.Count > 0)
            {
                var nextStep = task.CustomSteps
                    .FirstOrDefault(s => !s.IsDone);

                if (nextStep != null)
                {
                    insight.Content = $"Bước tiếp: {nextStep.Title}";
                }
            }


            // ✅ RULE 3: Overdue
            if (!string.IsNullOrEmpty(task.Deadline) &&
                DateTime.TryParse(task.Deadline, out var deadline))
            {
                var today = DateTime.Now.Date;

                if (deadline < today)
                {
                    var days = (today - deadline).Days;
                    insight.Content = $"🔴 Quá hạn {days} ngày";
                }
            }

            return insight;
        }
        // ── Inner types ──────────────────────────────────────────────────────
        private sealed record InsightRule(
            string Key,
            string Description,
            Func<CustomStep, bool> Check,
            int Score
        );
    }
}
