using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Views
{
    /// <summary>
    /// TaskCard UserControl — hiển thị một TaskItem cùng với Rounds / Steps / Insights.
    /// Bind qua TaskCardViewModel, yêu cầu feature flag EnableCustomTask = true để hiển thị phần mở rộng.
    /// </summary>
    public sealed partial class TaskCard : UserControl
    {
        // ── ViewModel (dependency-injected từ ngoài) ─────────────────────────
        public TaskCardViewModel ViewModel { get; }

        // ✅ THÊM NGAY ĐÂY (ngay dưới ViewModel)
        public Visibility InsightVisibility => ViewModel.HasInsightVisibility;


        // ── DependencyProperty để bind TaskItem từ ItemsControl bên ngoài ───
        public static readonly DependencyProperty TaskProperty =
            DependencyProperty.Register(
                nameof(Task),
                typeof(TaskItem),
                typeof(TaskCard),
                new PropertyMetadata(null, OnTaskChanged));

        public TaskItem? Task
        {
            get => (TaskItem?)GetValue(TaskProperty);
            set => SetValue(TaskProperty, value);
        }

        private static void OnTaskChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TaskCard card && e.NewValue is TaskItem task)
                card.ViewModel.LoadTask(task);
        }

        // ── Constructor ──────────────────────────────────────────────────────
        public TaskCard()
        {
            InitializeComponent();


            // Tạo ViewModel với DI thủ công (vì UserControl không có DI container tự động).
            // ApiService và StepInsightService được lấy từ App.Services nếu có, 
            // hoặc tạo mới theo Standalone pattern.
            var apiService = App.GetService<ApiService>();
            var insightService = App.GetService<StepInsightService>() ?? new StepInsightService();
            ViewModel = new TaskCardViewModel(apiService, insightService);
        }
    }
}
