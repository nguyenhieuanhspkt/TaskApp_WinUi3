# Kế hoạch Triển khai: Sửa lỗi mờ nhạt nút tác vụ nhanh - TaskApp WinUI 3

Tài liệu này đề xuất phương án tinh chỉnh cuối cùng cho giao diện của `TaskListPage.xaml` nhằm xử lý lỗi mờ nhạt nút tác vụ nhanh khi hiển thị.

---

## Hạng mục cần thực hiện (Bác sẽ trực tiếp code)

### Hạng mục 1: Sửa lỗi mờ nhạt nút tác vụ nhanh (Button Opacity Bug - `TaskListPage.xaml`)
* **Vấn đề:** Các nút tác vụ nhanh ("Gửi ý kiến", "Hoàn thành", "Hoàn thành (rà soát cuối)") đang bị gán thuộc tính `Opacity="0.15"` trực tiếp trên thẻ `<Button>` (ví dụ: `Background="{ThemeResource SystemControlBackgroundAccentBrush}" Opacity="0.15"`). Điều này làm cho toàn bộ nút (bao gồm cả icon `FontIcon` ở trong) bị mờ nhạt, trông giống như nút bị vô hiệu hóa (Disabled).
* **Đề xuất sửa:** 
  - Loại bỏ thuộc tính `Opacity="0.15"` ở thẻ `<Button>`.
  - Khai báo nền của nút bằng phần tử con `<Button.Background>` với một `SolidColorBrush` có `Opacity="0.15"`. Lúc này, chỉ có màu nền của nút là mờ nhẹ (xanh nhạt), còn icon bên trong vẫn giữ nguyên độ hiển thị sắc nét 100%.
  - Áp dụng tương tự cho cả 3 nút bấm tác vụ nhanh ở dòng 364, 369 và 374:
    ```xaml
    <!-- Nút Gửi ý kiến -->
    <Button Width="34" Height="34" CornerRadius="8" BorderThickness="0"
            Visibility="{x:Bind SentButtonVisibility}" Click="OnQuickSendClick"
            ToolTipService.ToolTip="Gửi ý kiến (Ctrl+Alt+S)">
        <Button.Background>
            <SolidColorBrush Color="{ThemeResource SystemAccentColor}" Opacity="0.15"/>
        </Button.Background>
        <FontIcon Glyph="&#xE736;" FontSize="12" Foreground="{ThemeResource SystemAccentColor}"/>
    </Button>

    <!-- Nút Hoàn thành -->
    <Button Width="34" Height="34" CornerRadius="8" BorderThickness="0"
            Visibility="{x:Bind DoneButtonVisibility}" Click="OnQuickDoneClick"
            ToolTipService.ToolTip="Hoàn thành (Ctrl+Alt+D)">
        <Button.Background>
            <SolidColorBrush Color="{ThemeResource SystemAccentColor}" Opacity="0.15"/>
        </Button.Background>
        <FontIcon Glyph="&#xE73E;" FontSize="12" Foreground="{ThemeResource SystemAccentColor}"/>
    </Button>

    <!-- Nút Hoàn thành (rà soát cuối) -->
    <Button Width="34" Height="34" CornerRadius="8" BorderThickness="0"
            Visibility="{x:Bind SentCompleteButtonVisibility}" Click="OnSentCompleteClick"
            ToolTipService.ToolTip="Hoàn thành (rà soát cuối)">
        <Button.Background>
            <SolidColorBrush Color="{ThemeResource SystemAccentColor}" Opacity="0.15"/>
        </Button.Background>
        <FontIcon Glyph="&#xE73E;" FontSize="12" Foreground="{ThemeResource SystemAccentColor}"/>
    </Button>
    ```

---

## Kế hoạch Xác minh (Verification Plan)

### Kiểm thử trực quan sau khi sửa
1. Mở ứng dụng, kiểm tra các hồ sơ đang xử lý (Doing).
2. Xác nhận 2 nút tác vụ nhanh (mũi tên gửi ý kiến và dấu tích hoàn thành) có phần nền xanh accent nhạt, nhưng **icon xanh bên trong hiển thị sắc nét, rõ ràng** (không còn bị mờ đục 0.15).
