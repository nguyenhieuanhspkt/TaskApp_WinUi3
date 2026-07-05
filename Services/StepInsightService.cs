using System;
using System.Collections.Generic;
using TaskApp_WinUI3.Models;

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
                    key: "missing_title",
                    description: "Tiêu đề bước chưa được đặt",
                    check: step => string.IsNullOrWhiteSpace(step.Title),
                    score: 0
                ),
                new InsightRule(
                    key: "short_title",
                    description: "Tiêu đề bước quá ngắn (< 5 ký tự)",
                    check: step => !string.IsNullOrWhiteSpace(step.Title) && step.Title.Trim().Length < 5,
                    score: 30
                ),
                new InsightRule(
                    key: "no_note",
                    description: "Bước chưa có ghi chú/mô tả chi tiết",
                    check: step => string.IsNullOrWhiteSpace(step.Note),
                    score: 50
                ),
                new InsightRule(
                    key: "step_done_no_note",
                    description: "Bước đã hoàn thành nhưng chưa có ghi chú",
                    check: step => step.IsDone && string.IsNullOrWhiteSpace(step.Note),
                    score: 40
                ),
                new InsightRule(
                    key: "ok",
                    description: "Bước đầy đủ thông tin",
                    check: step =>
                        !string.IsNullOrWhiteSpace(step.Title) &&
                        step.Title.Trim().Length >= 5 &&
                        !string.IsNullOrWhiteSpace(step.Note),
                    score: 100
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
            if (task.Rounds == null) return;
            foreach (var round in task.Rounds)
            {
                foreach (var step in round.Steps)
                {
                    var newInsights = GenerateInsights(step);
                    step.Insights.AddRange(newInsights);
                }
            }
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
