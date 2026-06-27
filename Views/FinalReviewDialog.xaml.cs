using Microsoft.UI.Xaml.Controls;
using System.Collections.Generic;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class FinalReviewDialog : ContentDialog
    {
        public Dictionary<string, string> Result
        {
            get
            {
                var dict = new Dictionary<string, string>
                {
                    ["ket_qua"] = KetQuaTextBox.Text,
                    ["ghi_chu"] = GhiChuTextBox.Text
                };
                if (DanhGiaCombo.SelectedItem is string danhGia)
                    dict["danh_gia"] = danhGia;
                return dict;
            }
        }

        public FinalReviewDialog(TaskItem task)
        {
            InitializeComponent();
            TaskInfoText.Text = $"#{task.Id} - {task.Title} ({task.Folder})";

            if (task.FinalReport.Count > 0)
            {
                task.FinalReport.TryGetValue("ket_qua", out string? ketQua);
                task.FinalReport.TryGetValue("ghi_chu", out string? ghiChu);
                KetQuaTextBox.Text = ketQua ?? "";
                GhiChuTextBox.Text = ghiChu ?? "";
            }
        }
    }
}
