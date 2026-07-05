# AI Integration — TaskApp_WinUI3

## Mục tiêu

Ứng dụng AI trong TaskApp mà **không tốn chi phí**, bằng cách xoay tua giữa nhiều API free tier. Khi một provider hết hạn mức hoặc lỗi, tự động fallback sang provider khác.

## Providers hỗ trợ

| Provider | Model | Free tier | Endpoint format |
|---|---|---|---|
| **Google Gemini** | `gemini-2.5-flash` | 500 req/ngày, 15 RPM | OpenAI-compatible (`/v1/chat/completions`) |
| **Groq** | `llama-3.3-70b-versatile` | ~1000 req/ngày, 30 RPM | OpenAI-compatible |
| **OpenRouter** | `google/gemma-3-4b-it:free` | ~200 req/ngày, 5 RPM | OpenAI-compatible |

Tất cả provider đều dùng chung **OpenAI SDK format** — chỉ khác `BaseUrl` và `ApiKey`.

## Kiến trúc

```
TaskApp cần gọi AI (insight, gợi ý, phân tích)
  └─ AiRotationService.PromptAsync()
       ├── Provider 1: Gemini → 429? → fallback
       ├── Provider 2: Groq  → 429? → fallback
       ├── Provider 3: OpenRouter → success → trả kết quả
       └── Hết list → throw "All providers failed"
```

## File dự kiến

| File | Loại | Mô tả |
|---|---|---|
| `Models/AiProviderConfig.cs` | Mới | Model: Name, BaseUrl, ApiKey, Model, DailyLimit, RpmLimit, Enabled |
| `Models/AiUsageState.cs` | Mới | Model theo dõi usage (requestsToday, rpmCounter, lastRpmReset) |
| `Services/AiRotationService.cs` | Mới | Core: xoay tua provider, circuit breaker, usage tracking, PromptAsync() |
| `ConfigLoader.cs` | Sửa | Đọc mảng AiProviders từ config.json |
| `config.json` | Sửa | Thêm mảng AiProviders |

## Cơ chế hoạt động

### Xoay tua (Rotation)

- Duyệt danh sách provider theo thứ tự ưu tiên (Gemini → Groq → OpenRouter)
- Provider bị skip nếu:
  - `Enabled == false`
  - Đã dùng `>= DailyLimit` trong ngày
  - Đang trong thời gian circuit breaker (fail 3 lần liên tiếp → skip 60s)
- Retry tối đa 2 lần mỗi provider (nếu lỗi tạm thời 408/500/502)

### OpenAI-compatible request format

```json
POST {BaseUrl}/chat/completions
Authorization: Bearer {ApiKey}
Content-Type: application/json

{
  "model": "{Model}",
  "messages": [
    {"role": "system", "content": "..."},
    {"role": "user", "content": "..."}
  ],
  "temperature": 0.3
}
```

### Circuit breaker

- 3 lần fail liên tiếp → skip provider đó trong 60s (lưu `SkipUntil`)
- Reset khi hết thời gian hoặc restart app

### Usage tracking

- **Daily**: `requestsToday` đếm trong bộ nhớ, reset khi ngày mới
- **RPM**: bộ đếm phụ, reset mỗi phút
- Khi daily limit đạt ≥90% → ưu tiên provider khác

## Tích hợp vào FinalReviewDialog

Thay vì hardcode insight (tính tay duration, diff, cảnh báo), AI có thể:

- Phân tích duration bất thường ("Thời gian 30 ngày cho hồ sơ đơn giản — có thể cần kiểm tra")
- Gợi ý hành động ("Hồ sơ đã chờ bổ sung 15 ngày — nên nhắc chủ đầu tư")
- Tóm tắt lịch sử xử lý

**Hardcode logic vẫn giữ làm fallback** — nếu AI fail, insight vẫn hiển thị số liệu tính tay.

## Cấu hình mẫu (`config.json`)

```json
"AiProviders": [
  {
    "Name": "Gemini",
    "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai",
    "ApiKey": "",
    "Model": "gemini-2.5-flash",
    "DailyLimit": 500,
    "RpmLimit": 15,
    "Enabled": true
  },
  {
    "Name": "Groq",
    "BaseUrl": "https://api.groq.com/openai/v1",
    "ApiKey": "",
    "Model": "llama-3.3-70b-versatile",
    "DailyLimit": 1000,
    "RpmLimit": 30,
    "Enabled": true
  },
  {
    "Name": "OpenRouter",
    "BaseUrl": "https://openrouter.ai/api/v1",
    "ApiKey": "",
    "Model": "google/gemma-3-4b-it:free",
    "DailyLimit": 200,
    "RpmLimit": 5,
    "Enabled": false
  }
]
```

## Safety

- AI là **lớp tăng cường**, không thay thế logic hardcode
- User thấy insight từ AI dưới dạng gợi ý, không phải mệnh lệnh
- Nếu API fail hoặc timeout → im lặng fallback về hardcode, không crash app
- API key lưu trong `config.json` (đã có trong `.gitignore`)
