# LineConsole

LineConsole 是一個讓店家串接並管理自己 LINE 官方帳號的後台：圖文選單（含排程）、好友（LINE Webhook）、概覽儀表板等。

> 改版中，目標是部署到 AWS、正式收費的 SaaS。計畫見 [docs/PLAN.md](docs/PLAN.md)，現況見 [docs/STATUS.md](docs/STATUS.md)。目前可以一行指令啟動「展示模式」，不需要 LINE 帳號。

---

## 快速開始

不需要 LINE 帳號，也不需要資料庫。

**方法一：.NET＋Node（.NET 10 SDK、Node 20 以上）**

```
git clone https://github.com/DHoper/LineConsole.git
cd LineConsole
dotnet run --project LineConsole.Server
```

- 第一次執行會自動建置前端，大約一分鐘。
- 打開 http://localhost:5294

**方法二：Docker**

```
docker compose up --build
```

- 打開 http://localhost:8080

**展示帳號**：`demo@lineconsole.dev`／`Demo1234`（登入頁可以一鍵帶入）

- 展示模式的資料都是假的，LINE 也是模擬的。
- 可以隨意操作，重新啟動就會還原。
- API 文件：http://localhost:5294/swagger

---

## 功能

| 功能 | 狀態 |
|------|------|
| 註冊、登入：Email 驗證、忘記密碼、密碼錯太多次鎖定、登入憑證放 httpOnly cookie、登出所有裝置 | 完成 |
| 店家工作區與團隊：邀請員工（擁有者、管理員、成員三種權限）、一個人可加入多個店家、操作紀錄 | 完成 |
| 新手引導：綁定官方帳號時自動設定 Webhook 網址、自動匯入既有好友 | 完成 |
| LINE 官方帳號管理：新增時向 LINE 驗證 token、憑證加密存放、多帳號切換 | 完成 |
| 圖文選單：建立（含分區編輯）、預覽、設為預設、刪除 | 完成 |
| 圖文選單排程：指定時段自動上線，結束後自動還原原本的預設選單 | 完成 |
| LINE Webhook：簽章驗證（X-Line-Signature）、重送去重、先存收件匣再由背景服務處理 | 完成 |
| 好友管理：加入、封鎖、最後互動時間；搜尋、篩選、分頁；勾選批次貼標籤；CSV 匯入標籤、匯出名單 | 完成 |
| 概覽儀表板：好友人數 30 天趨勢、每日新增與封鎖、排程狀態 | 完成 |
| 標籤：手動、CSV、自動貼標（加入好友、點圖文選單、傳關鍵字、點推播連結） | 完成 |
| 分眾：標籤組合＋加入天數、即時人數；依分眾顯示不同圖文選單（背景分批套用） | 完成 |
| 推播訊息：文字、圖片、按鈕卡片；全部好友或分眾；測試發送；立即或預約；分批發送與失敗重試（不會重複發）；點擊追蹤（含知道誰點了、點了自動貼標籤）；本月剩餘則數 | 完成 |
| 自動回覆：加好友歡迎訊息、關鍵字回覆（可順便貼標籤）、營業時間外回覆、AI 客服（照店家資料回答，答不了就貼標籤請真人）、回覆紀錄；用 LINE 的免費回覆，不算則數 | 完成 |
| 對話收件匣（後台看訊息、手動回覆） | 延後，先給店家試用再決定 |
| 方案與綠界收款 | 規劃中（M10） |

展示模式可以看的幾個動態：

- 啟動 2 分鐘後，咖啡館的「週年慶活動選單」會依排程自動變成預設選單，10 分鐘後自動還原。開著圖文選單頁就看得到。
- 團隊成員頁有一筆寄給 `staff@example.com` 的邀請。展示模式不會真的寄信，信都在「寄出的信」頁面（`/demo/emails`，登入頁下方有連結，輸入 `staff@example.com` 查看）：打開邀請信的連結就能用員工身分註冊，看員工能做和不能做的事。
- 概覽頁的「模擬 LINE Webhook」：由系統扮演 LINE 送出事件（新好友、封鎖、傳訊息），走的是正式的驗簽、去重流程。
  - 「LINE 重送上一個事件」會被去重擋下。
  - 「送一個偽造簽章的請求」會被拒絕（401）。
  - 在輸入框打「我想訂位」送出，那位好友會被自動貼上「想訂位」；按「好友點圖文選單」會貼上「想邀請朋友」。
- 「分眾」頁：咖啡館的「VIP 與常客」會看到「會員專區選單」，其他人看預設選單。到好友管理替某位好友貼上「VIP」，分眾頁的人數和套用結果幾秒內就會更新。
- 「推播訊息」頁：有兩則已發送（看得到送出人數、點擊數；會員優惠那則看得到「12 位點過」，點過的人自動貼上「對優惠有興趣」）、一則明天早上的預約、一則草稿。按「新增推播」寫一則、上傳圖片、加按鈕卡片，先「測試發送」給幾位好友，再「發送」：幾秒內就會變成「已發送」，上方的本月則數也會跟著變。打開結果頁的短網址（`/r/...`）點一下，點擊數就會加一。
- 「自動回覆」頁：咖啡館已經設好歡迎訊息、5 條關鍵字、營業時間（週二公休）和 AI 客服，「回覆紀錄」看得到啟動時模擬的客人訊息怎麼被回覆（其中一則客訴轉給真人、貼上「需要真人回覆」）。在「試試看：扮演客人傳一句話」打「菜單」會走關鍵字，打「附近可以停車嗎」會由 AI 回答。展示模式的 AI 是假的，不連網、不花錢。

---

## 執行模式

| 模式 | 資料庫 | LINE | 用途 |
|------|--------|------|------|
| `Demo`（預設） | SQLite 記憶體資料庫，啟動時放入展示資料 | 模擬（`FakeLineClient`） | 展示、開發 |
| `Live` | PostgreSQL，啟動時自動套用 migration | 真的 LINE Messaging API | 正式使用 |

正式模式要設定以下三項（用環境變數或 `dotnet user-secrets`，不要寫進檔案）：

- `LineConsole__Mode=Live`
- `ConnectionStrings__DefaultConnection`（PostgreSQL，例如 `Host=...;Database=lineconsole;Username=...;Password=...`）
- `Jwt__Key`（至少 32 字元）

另外正式模式會用 AWS SES 寄驗證信、忘記密碼和邀請信，信裡的連結用 `LineConsole__PublicUrl`（網站網址）組成，Webhook 自動設定也用這個網址。本機試正式模式沒有 SES 的話，設 `LineConsole__Email__Provider=outbox`，信會放在 `/demo/emails` 看（`docker compose --profile live` 已經這樣設）。

用 Docker 的話，複製 `.env.example` 成 `.env` 填好，再執行 `docker compose --profile live up --build`。

正式環境（AWS）的部署方式見 [docs/DEPLOY.md](docs/DEPLOY.md)：機密從 AWS SSM 讀，不用環境變數檔。

**Webhook**：在 LINE Developers 把 Webhook URL 設成 `https://你的網域/api/webhooks/line/{官方帳號 ID}`，並開啟「Use webhook」。完整網址在概覽頁可以直接複製。

---

## 技術架構

| 層級 | 技術 |
|------|------|
| 後端 | ASP.NET Core（.NET 10），Clean Architecture 分層：Domain、Application、Infrastructure、Server |
| 前端 | React 19＋TypeScript＋Vite＋Ant Design 6（排版用 Tailwind） |
| 資料庫 | PostgreSQL＋EF Core（展示模式用 SQLite） |
| 認證 | ASP.NET Identity＋JWT（瀏覽器用 httpOnly cookie） |
| 外部整合 | LINE Messaging API、AWS SES（寄信）、DeepSeek API（AI 客服；可改用 Anthropic Claude） |
| 測試、CI | xUnit v3（單元、整合，SQLite 與 PostgreSQL 各跑一次）、Playwright（端對端）、GitHub Actions |
| 部署 | AWS 東京：CloudFront → EC2（Docker：Caddy、程式、PostgreSQL）；雲端藍圖在 `DHoper/protogonos-infra` |

---

## 開發

| 做什麼 | 指令 |
|---|---|
| 前端熱更新 | `dotnet run --project LineConsole.Server --launch-profile dev`（會一起開 Vite） |
| 測試 | `dotnet test --solution LineConsole.sln`（加 `LINECONSOLE_TEST_POSTGRES=<連線字串>` 改用 PostgreSQL） |
| 端對端測試 | 在 `lineconsole.client` 執行 `npm run build`，再執行 `npx playwright test`。會自動用展示模式啟動後端；本機用已安裝的 Edge，不另外下載瀏覽器 |
| 新增 migration | `dotnet tool restore`，再 `dotnet ef migrations add <名稱> -p LineConsole.Infrastructure -s LineConsole.Server -o Data/Migrations` |

變更紀錄見 [CHANGELOG.md](CHANGELOG.md)。
