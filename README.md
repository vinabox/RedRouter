# RedRouter AI Gateway

RedRouter là một gateway đơn giản viết bằng ASP.NET Web API (OWIN self-host) cung cấp một giao diện tương thích OpenAI và chuyển tiếp yêu cầu đến nhiều nhà cung cấp AI (ví dụ: OpenAI, Claude, Gemini).

Tính năng chính
- Điểm cuối tương thích OpenAI: `/v1/chat/completions` (hỗ trợ cả truy vấn bình thường và streaming/SSE).
- Chuyển hướng model và ưu tiên provider: ánh xạ model tới provider, hỗ trợ ưu tiên theo mảng (cũ) hoặc theo số (nhỏ hơn = ưu tiên cao hơn).
- Auto-fallback: khi provider thất bại, tự động thử provider tiếp theo theo thứ tự ưu tiên.
- Quota-aware fallback + cooldown: khi provider trả HTTP 429, RedRouter sẽ tạm khoá provider đó trong khoảng thời gian cooldown (dùng header `Retry-After` nếu có, nếu không dùng `ProviderCooldownSeconds` trong `appsettings.json` hoặc mặc định 60s) và tiếp tục fallback.
- Streaming (SSE): chuyển tiếp từng chunk streaming từ provider tới client dưới định dạng SSE.
- Middleware API key đơn giản: bảo vệ API bằng API key cấu hình trong `appsettings.json`.
- Endpoint admin: xem và xoá trạng thái provider bị disable qua `/admin/disabled` và `/admin/disabled/clear`.

Chạy nhanh
1. Restore và chạy:

```powershell
dotnet restore
dotnet run --project RedRouter
```

2. Cấu hình: chỉnh `appsettings.json` ở gốc project. Các phần quan trọng:

- `AIProviders`: cấu hình cho từng provider (ApiKey, BaseUrl).
- `ModelRouting`: ánh xạ model và ưu tiên provider.

	Ví dụ ưu tiên theo mảng (legacy):

```json
"ModelRouting": {
	"priority": ["OpenAI", "Claude", "Gemini"],
	"map": {
		"gpt-4o": "OpenAI",
		"claude-sonnet": "Claude"
	}
}
```

	Ví dụ ưu tiên theo số (khuyến nghị):

```json
"ModelRouting": {
	"priority": { "OpenAI": 1, "Claude": 2, "Gemini": 3 },
	"map": { "gpt-4o": "OpenAI" }
}
```

- `ProviderCooldownSeconds`: thời gian mặc định (giây) để tạm khoá provider nếu không có header `Retry-After` (mặc định là `60`).

API
- Chat completions (không streaming):

	POST /v1/chat/completions

	Body: cùng định dạng với `ChatCompletionRequest` (messages, model, temperature, max_tokens, stream boolean).

- Streaming: set `stream: true` trong body; server trả về `text/event-stream` và truyền SSE chunks.

Admin
- GET `/admin/disabled` — trả về JSON danh sách provider đang bị disable cùng timestamp `disabledUntilUtc`.
- POST `/admin/disabled/clear?provider=Name` — xoá trạng thái disable cho provider cụ thể (`provider` là tên). Nếu không truyền `provider` sẽ xoá tất cả.

Ví dụ sử dụng
- Xem provider đang bị disable:

```powershell
curl http://localhost:5000/admin/disabled
```

- Xoá tất cả provider bị disable:

```powershell
curl -X POST http://localhost:5000/admin/disabled/clear
```

Ghi chú & đề xuất tiếp theo
- Endpoint admin hiện chưa được bảo vệ — hãy cân nhắc thêm xác thực (API key, Basic/Auth) nếu đưa ra môi trường production.
- Trạng thái tạm khoá hiện lưu trong bộ nhớ process (in-memory). Với triển khai nhiều instance, nếu cần đồng bộ trạng thái giữa các instance thì nên lưu state vào Redis hoặc database.

Tôi có thể giúp tiếp:
- Thêm ví dụ `appsettings.json` với priority numeric và `ProviderCooldownSeconds`.
- Bảo vệ endpoint admin bằng API key.
- Lưu trạng thái provider bị disable vào Redis để đồng bộ nhiều instance.
