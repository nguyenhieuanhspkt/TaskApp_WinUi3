using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;

namespace TaskApp_WinUI3.ViewModels
{
    /// <summary>
    /// ViewModel cho TaskCard — quản lý hiển thị Rounds / Steps / Insights của một TaskItem.
    /// Constructor Injection: ApiService + StepInsightService.
    /// </summary>
    public partial class TaskCardViewModel : ObservableObject
    {
        private readonly ApiService _apiService;
        private readonly StepInsightService _insightService;

        // ── Bound task ───────────────────────────────────────────────────────
        [ObservableProperty]
        private TaskItem? _task;

        // ── Rounds collection ────────────────────────────────────────────────
        [ObservableProperty]
        private ObservableCollection<TaskRound> _rounds = [];

        // ── Selected round/step ──────────────────────────────────────────────
        [ObservableProperty]
        private TaskRound? _selectedRound;

        [ObservableProperty]
        private CustomStep? _selectedStep;

        // ── UI state ─────────────────────────────────────────────────────────
        [ObservableProperty]
        private bool _isExpanded = false;

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        private string _statusMessage = string.Empty;

        // ── Feature flag ─────────────────────────────────────────────────────
        public bool EnableCustomTask => Helpers.ConfigLoader.EnableCustomTask;

        // ── Constructor ──────────────────────────────────────────────────────
        public TaskCardViewModel(ApiService apiService, StepInsightService insightService)
        {
            _apiService = apiService ?? throw new ArgumentNullException(nameof(apiService));
            _insightService = insightService ?? throw new ArgumentNullException(nameof(insightService));
        }

        // ── Load ─────────────────────────────────────────────────────────────
        public void LoadTask(TaskItem task)
        {
            Task = task;
            Rounds.Clear();

            if (task.Rounds != null)
            {
                foreach (var r in task.Rounds)
                    Rounds.Add(r);
            }

            StatusMessage = Rounds.Count == 0
                ? "Chưa có vòng thẩm định"
                : $"{Rounds.Count} vòng · {Rounds.Sum(r => r.StepCount)} bước";
        }

        // ── Commands ─────────────────────────────────────────────────────────

        [RelayCommand]
        private void ToggleExpand()
        {
            IsExpanded = !IsExpanded;
        }

        [RelayCommand]
        private async Task AddRoundAsync()
        {
            if (Task == null) return;

            var round = new TaskRound
            {
                Name = $"Vòng {Rounds.Count + 1}",
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")
            };

            Task.Rounds ??= [];
            Task.Rounds.Add(round);
            Rounds.Add(round);
            SelectedRound = round;

            await SaveTaskAsync();
            StatusMessage = $"{Rounds.Count} vòng · {Rounds.Sum(r => r.StepCount)} bước";
        }

        [RelayCommand]
        private async Task RemoveRoundAsync(TaskRound? round)
        {
            if (round == null || Task?.Rounds == null) return;

            Task.Rounds.Remove(round);
            Rounds.Remove(round);
            if (SelectedRound == round) SelectedRound = null;

            await SaveTaskAsync();
            StatusMessage = $"{Rounds.Count} vòng · {Rounds.Sum(r => r.StepCount)} bước";
        }

        [RelayCommand]
        private async Task AddStepAsync(TaskRound? round)
        {
            if (round == null) return;

            var step = new CustomStep
            {
                Title = $"Bước {round.Steps.Count + 1}",
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")
            };

            round.Steps.Add(step);

            // Auto-generate insights theo rules
            var insights = _insightService.GenerateInsights(step);
            step.Insights.AddRange(insights);

            SelectedStep = step;
            await SaveTaskAsync();
            OnPropertyChanged(nameof(Rounds));
            StatusMessage = $"{Rounds.Count} vòng · {Rounds.Sum(r => r.StepCount)} bước";
        }

        [RelayCommand]
        private async Task ToggleStepDoneAsync(CustomStep? step)
        {
            if (step == null || Task == null) return;

            step.IsDone = !step.IsDone;

            // Regenerate insights sau khi đổi trạng thái
            var newInsights = _insightService.GenerateInsights(step);
            step.Insights.AddRange(newInsights);

            await SaveTaskAsync();
            OnPropertyChanged(nameof(Rounds));
        }

        [RelayCommand]
        private async Task SaveTaskAsync()
        {
            if (Task == null) return;
            try
            {
                IsLoading = true;
                await _apiService.UpdateTaskAsync(Task);
            }
            catch (Exception ex)
            {
                StatusMessage = $"Lỗi lưu: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
