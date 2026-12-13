# 變更紀錄

格式參考 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)。改版在 `revamp` 分支進行，每個里程碑一次提交。

## [未發佈] revamp

### M6 店家帳號與團隊（SaaS 帳號基礎）

**新增**
- **店家工作區（多租戶）**：
  - 每個註冊的人自動有一個自己的店家，是擁有者；官方帳號屬於店家，不是個人。
  - 不是這個店家的成員看不到它的資料（回 404）；權限不夠回 403。
  - 一個人可以加入多個店家，畫面上方切換。前端每個請求帶 `X-Workspace-Id`，沒帶就用最早加入的店家。
  - 同一個 LINE Channel ID 全平台只能綁一次。
- **團隊與角色**：擁有者 > 管理員 > 成員。
  - 邀請：用 Email 寄邀請連結，7 天有效，只能用受邀的 Email 加入；再邀一次同一個人，舊連結自動作廢。
  - 只有擁有者能邀請管理員、改角色；管理員能邀請和移除成員；不能移除自己和擁有者；擁有者不能退出。
  - 用邀請連結註冊會直接加入那個店家，Email 視為已驗證。
  - 「團隊成員」頁：成員名單、等待接受的邀請、角色說明、店家改名。
- **Email**：
  - 正式模式用 AWS SES 寄信（`LineConsole:Email:Provider=ses`，正式模式預設）；展示模式寄到程式內的「信箱」，在 `/demo/emails` 可以看。
  - 註冊驗證信、忘記密碼（重設密碼連結）、邀請信；連結 24 小時有效（邀請 7 天）。
- **登入安全**：
  - 正式模式要先點驗證信才能登入（`LineConsole:Auth:RequireConfirmedEmail`，展示模式預設不用）。
  - 密碼至少 8 碼且含數字；連續錯 5 次鎖 15 分鐘；錯誤訊息統一為「Email 或密碼不正確」，不透露帳號存不存在。
  - 忘記密碼、重寄驗證信一律回成功，不透露 Email 有沒有註冊。
  - 登入憑證改放 **httpOnly cookie**（`lc_session`，SameSite=Strict），網頁程式讀不到，不再存在瀏覽器的 localStorage。
  - 防跨站偽造請求：用 cookie 登入的修改類請求必須帶 `X-LineConsole-Client: web`。
  - 憑證 7 天有效（`Jwt:LifetimeHours`），剩不到一半自動換新。
  - 改密碼、重設密碼、「登出所有裝置」會讓其他裝置的登入失效（憑證裡帶安全戳記；同一台主機上立刻生效，最慢 1 分鐘）。
  - 展示帳號不能改密碼、不能被鎖住、不能登出所有裝置，避免別人把展示帳號弄壞。
  - 「帳號設定」頁：改名字、改密碼、登出所有裝置。
- **操作紀錄**：綁定／解除官方帳號、邀請、改角色、移除成員、店家改名等都會記下誰、什麼時候、從哪個 IP 做的；管理員以上可以看。
- **背景工作佇列**（`background_jobs` 表）：
  - 存在資料庫，重開機不會掉；同一筆工作只會被一個執行者領走（條件更新），10 分鐘沒做完視為卡住重領。
  - 失敗自動重試，間隔 30 秒起每次加倍、最多 1 小時；確定不會成功的錯誤直接標成失敗。
- **新手引導**：
  - 綁定官方帳號時，自動向 LINE 設定 Webhook 網址、確認有開啟、送一次測試；網址 LINE 連不到（本機、非 https）時標成「尚未設定」並說明原因，可以按「重新設定」。
  - 自動匯入既有好友（背景工作，每頁 1,000 人、逐一查暱稱）；LINE 只開放認證帳號匯入，不是認證帳號就顯示友善說明。
  - 官方帳號頁顯示 Webhook 狀態、匯入進度（每 2 秒更新）；還沒綁帳號時顯示三步驟引導。
- 展示模式：示範店家「LineConsole 示範店家」、咖啡館多 18 位之前就加入的好友（會被匯入）、選物店是未認證帳號、一筆還沒接受的員工邀請。
- 測試增加到 109 個：
  - 團隊 6 個：註冊就有自己的店家、不同店家互相看不到、邀請員工註冊加入並依角色限制、已有帳號的人接受邀請後切換店家、取消的邀請不能用、同一個 LINE 頻道不能被兩個店家綁定。
  - 登入流程 7 個：要先驗證 Email、不存在的 Email 也回成功但不寄信、錯 5 次鎖住、重設密碼後舊登入失效且連結只能用一次、改密碼後其他裝置登出、cookie 登入要帶防偽標頭、展示帳號不能改密碼。
  - 新手引導 5 個：自動設定 Webhook、匯入好友分頁抓完且重跑不重複、未認證帳號給說明不重試、一般成員不能匯入、背景工作失敗重試與超過次數標失敗。
  - 官方帳號存取 6 個改成以店家和角色判斷。
  - 管理員 1 個：用 `Seed:AdminEmail` 建的管理員能登入、有自己的店家，重開機不重複建立。

**移除**
- `api/users` 刪除使用者的 API：任何登入的人都能用 ID 刪掉別人的帳號，是安全漏洞。
- 舊的 `LineOfficialAccountViewModel`、`useLoginMutation`（前端不再自己存憑證）。

**改變**
- 登入回應不再附官方帳號清單，前端改呼叫 `GET /api/accounts`。
- API 的列舉值改用文字輸出（例如 `"Owner"`），不再是數字。
- 資料庫 `Initial` migration 重新產生（還沒有正式資料庫，上線前每個里程碑都重新產生一次）。
- 用 `Seed:AdminEmail` 建的管理員帳號也會有個人資料和自己的店家（「平台管理」），不然登入會失敗。
- `docker compose --profile live`（本機試正式模式）改把信放在 `/demo/emails`，不需要 AWS SES 也能完成 Email 驗證。

### M4 正式環境地基（為了部署到 AWS、正式收費）

計畫、決策、上線步驟見 `docs/PLAN.md`、`docs/DECISIONS.md`、`docs/DEPLOY.md`。

**改變**
- 資料庫 SQL Server → **PostgreSQL**（Npgsql 10.0.4）。
  - 舊 migration 全刪，重新產生 `Initial`。
  - 所有時間欄位統一存 UTC（PostgreSQL `timestamptz` 只收 UTC）。
  - 有連線字串就用 PostgreSQL，沒有就用 SQLite 記憶體資料庫；`Live` 模式沒設連線字串直接啟動失敗。
  - `docker compose --profile live` 改用 `postgres:17-alpine`。
- 套件全部升到最新修補版（.NET 10.0.16、Serilog 4.4.2、xunit.v3 4.0.4 等），開啟間接相依鎖版本。
  - 修掉 3 個已知漏洞：`Microsoft.Bcl.Cryptography`（高）、`Microsoft.Extensions.Identity.Core`（高）、`Microsoft.AspNetCore.Identity.EntityFrameworkCore`（中）。
- `Live` 模式日誌改成 JSON 輸出到標準輸出（給 CloudWatch），不再寫檔。
- 拿掉程式裡的 HTTPS 轉址（HTTPS 由 CloudFront 和 Caddy 處理），正式模式加 HSTS。

**新增**
- **CloudFront 來源鎖定**：設了 `LineConsole:Edge:OriginSecret` 後，沒帶正確 `X-Origin-Verify` 標頭的請求一律 403；訪客 IP 改讀 `CloudFront-Viewer-Address`（或 `X-Forwarded-For` 最後一個）。
- **限流**：登入/註冊每個 IP 每分鐘 20 次、其他 API 每個 IP 600 次、Webhook 每個官方帳號 3,000 次；超過回 429 和 `Retry-After`。
- **安全標頭**：`X-Content-Type-Options`、`X-Frame-Options`、`Referrer-Policy`、`Permissions-Policy`。
- **健康檢查**：`/healthz`（程式活著）、`/readyz`（資料庫連得上）。
- **雲端機密**：設 `LineConsole:Ssm:Path` 後啟動時從 AWS SSM 參數存放區讀設定。
- `/api/system/info` 回報版本號（建映像時寫入 commit）。
- **CI**：另外對真的 PostgreSQL 17 跑全部測試。
- **自動部署** `deploy.yml`：`main` 的 CI 通過 → ARM 映像推到 ECR → 等正式網址回報新版本號、`/readyz` 正常才算成功。repo 變數 `DEPLOY_ENABLED=true` 才會執行。
- 測試增加到 88 個：健康檢查、來源鎖定（沒帶、帶錯、健康檢查例外）、限流（超過回 429、不同訪客分開算、偽造 `X-Forwarded-For` 沒用）、安全標頭、`Live` 沒設資料庫啟動失敗。
- `CLAUDE.md`、`docs/`：給之後的會話接手用。

**雲端（在 `DHoper/protogonos-infra`，分支 `infra/lineconsole`，等核准）**
- 東京共用主機 EC2 t4g.small（PostgreSQL 17 裝在主機上、每天備份到 S3）、CloudFront、ECR、媒體 S3、SES，約 US$22–23/月。
- 主機上的設定在本機用 Docker 預演過：程式以正式模式連上資料庫、自動建表、註冊登入正常；備份檔還原到全新的資料庫，資料完整。

### M3 好友、LINE Webhook、概覽儀表板

**新增**
- LINE Webhook 接收端 `POST /api/webhooks/line/{官方帳號 ID}`（不需登入，靠簽章證明是 LINE 送的）：
  - 簽章驗證：`X-Line-Signature` = Base64(HMAC-SHA256(Channel Secret, 原始 body))，用 `CryptographicOperations.FixedTimeEquals` 比對，避免時間差攻擊。簽章不對或沒有簽章回 401，什麼都不存。
  - 去重：LINE 沒收到 200 會重送同一個 `webhookEventId`。同一個帳號的 `webhookEventId` 只收一次，兩道防線：
    - 先查有沒有收過（一般的重送）。
    - 資料庫唯一索引 `(account_id, webhook_event_id)`，擋同時送到的重複請求。插入失敗時再查一次，確定是重複才略過，其他資料庫錯誤照常回錯（LINE 會再送）。
  - 收件匣（Inbox）：驗簽、去重後先存進 `line_webhook_events` 就回 200，不在請求裡做事（LINE 要求盡快回應）。
    - 背景服務 `WebhookInboxWorker` 處理收件匣：收到新事件馬上被叫醒，沒有的話每 5 秒檢查一次（重開機後接著處理）。
    - 每筆事件記錄狀態（待處理、完成、略過、失敗）和原因。
  - LINE Developers 按「Verify」送的空事件回 200。
- 事件處理 `WebhookEventProcessor`：
  - follow：新好友（向 LINE 查暱稱、頭像）或解除封鎖；unfollow：封鎖；message：更新最後互動時間。其他類型、群組事件標成略過。
  - LINE 不保證送達順序：每個好友記住最後一個狀態事件的時間，比它舊的事件晚到就忽略，不會把新的狀態蓋掉。
  - 只有真的改變狀態的 follow、unfollow 才計入統計；過時或重複的事件標成略過，儀表板不會多算。
- 好友名單 `GET /api/accounts/{id}/friends`：依狀態篩選、用顯示名稱搜尋、分頁（每頁最多 100 筆）。
- 概覽儀表板 `GET /api/accounts/{id}/dashboard`：
  - 好友人數、今天新增、今天封鎖、累計封鎖。
  - 近 30 天每天的新增、封鎖、當天結束時的人數。日期以台北時間計算（`LineConsole:TimeZone` 可以改）。
  - 圖文選單數、待執行和進行中的排程數。
- 前端：
  - 「概覽」頁：好友人數趨勢圖、每日新增與封鎖圖（新增在基準線上、封鎖在下）、表格檢視。
    - 圖表自己用 SVG 畫，沒有加圖表套件。滑鼠和鍵盤（左右鍵）都可以看每一天的數字。
    - 配色亮色、暗色各自用驗證腳本檢查過色盲辨識度和對比。
  - 「好友管理」頁：搜尋、狀態篩選、分頁。
  - 「概覽」「好友管理」從「規劃中」移到正式選單，登入後的首頁改成概覽。
- 展示模式：
  - 兩個官方帳號各有 30 天的好友歷史（固定亂數種子，每次啟動數字都一樣），包含一次活動造成的加入高峰和之後的封鎖。
  - 這些資料是組成 LINE 格式的事件、用 Channel Secret 簽章後送進 Webhook 產生的，跟真的 LINE 送進來走同一條路。
  - 概覽頁的「模擬 LINE Webhook」：新好友加入、好友封鎖、好友傳訊息、LINE 重送上一個事件（會被去重擋下）、送一個偽造簽章的請求（會被 401 拒絕）。
  - 模擬 LINE 補上 `GET /v2/bot/profile/{userId}`。
- 端對端測試（Playwright）：展示帳號登入 → 建立圖文選單（上傳圖片、套 2×2 版型、四個區塊填動作、送出）→ 建立排程 → 看到「待執行」。
  - 本機用已經安裝的 Edge，不另外下載瀏覽器；CI 用 Playwright 的 Chromium（只裝 headless shell、有快取），失敗時上傳 trace 和截圖。
- 測試增加到 76 個（另外 1 個端對端）：
  - 簽章 11 個：跟 openssl 算出來的參考值比對、body 改一個字、別的 secret、空的、格式不對、長度不對。
  - 好友狀態 4 個：封鎖後重新加入、舊事件晚到、重複加入、舊訊息不會蓋掉新的時間。
  - Webhook 整合 13 個（真的 HTTP 請求，簽章由測試自己算）：
    - 收下並處理成好友、簽章錯誤 401 且不存、帳號不存在 404、Verify 空事件 200。
    - 重送只存一筆且只算一次、同一個事件 8 個請求同時送到只存一筆、資料庫唯一索引擋重複。
    - 舊事件晚到不改狀態、不支援的事件標成略過。
    - 儀表板每日數字、好友篩選和分頁、別人看不到、展示資料、模擬按鈕走正式流程。

**修正（這次發現的）**
- **乾淨環境的 Release 建置會間歇失敗**（CS2012 檔案被占用）：測試專案參考後端時加了 `SkipSpaBuild=true`，後端和它參考的專案被當成另一組設定再編一次，跟方案建置平行搶同一個 obj 檔。
  - 從 M0 就有，之前剛好沒碰到。這次清空 Release 輸出後重建就重現。
  - 拿掉這個參數（前端已經建好時後端本來就不會觸發 npm）。現在每個專案只編一次，清空重建連續 3 次都成功。
- 展示模式啟動要 8 秒：大量寫入時 EF 一直追蹤已經存好的資料，每次存檔都要掃一遍，越後面越慢。存完就不再追蹤，灌資料從 8.1 秒降到 3.2 秒，後端測試從 14 秒降到 8 秒。

**已知限制（M5 寫成 ADR）**
- 收件匣的背景服務跟排程一樣在程式裡跑：同時開好幾個執行個體會重複處理。目前是單一執行個體。
- 收件匣沒有清理機制，事件會一直累積。
- 接上 Webhook 之前就加入的好友，要等他們有動作（傳訊息、封鎖）才會出現在名單上。這種好友算成「原本就在」，不會算進新增。

### M2 官方帳號管理、圖文選單排程

**新增**
- 官方帳號管理（`/api/accounts`、「官方帳號」頁）：
  - 列表、新增、切換、解除綁定。
  - 新增時先拿 Access Token 呼叫 LINE 的 `GET /v2/bot/info`，LINE 接受才存，並記下 `@ID`。
  - 同一個使用者不能重複綁同一個 Channel。
  - 解除綁定只刪本地資料（帳號、選單紀錄、排程），LINE 上的選單不受影響。
- 憑證加密：Channel Secret、Access Token 用 ASP.NET Data Protection 加密後存放，API 回應不含這兩個值（只進不出）。
  - 加密金鑰存在資料庫（`DataProtectionKeys`），容器重開、換機器都還解得開。
  - M0 以前的明碼舊資料照樣讀得到，下次寫入時加密。
- 圖文選單排程（`/api/accounts/{id}/richmenu/schedules`）：
  - 指定時段把選單設成預設，結束後自動還原成「排程前的預設選單」。
  - 規則寫在領域模型 `RichMenuSchedule`：
    - 狀態：待執行、進行中、完成、取消、失敗、錯過。
    - 同一個帳號的時段不能重疊。
    - 結束時如果預設選單已經被手動換掉，就尊重手動的設定，不去動它。
    - 整段時間伺服器都沒執行到（例如停機）的排程直接跳過，不補做。
  - `RichMenuScheduleRunner` 處理到期的排程，時間由呼叫的人傳入，測試可以任意指定時間。
    - 每個排程各自處理、各自存檔，一個失敗不影響其他排程，重複執行也安全。
  - 背景服務 `RichMenuScheduleWorker`（BackgroundService＋PeriodicTimer）定時呼叫執行器。展示模式每 10 秒一次，正式模式每 30 秒一次。
- 前端：
  - 官方帳號頁、新增帳號對話框（展示模式有提示：token 用 invalid 開頭可以看 LINE 拒絕的情況）。
  - 上方帳號清單改成即時從 API 讀。
  - 圖文選單卡片有「設定排程」和排程時段；頁面下方有排程清單，可以取消還沒開始的排程。
  - 每 10 秒重抓一次，排程切換時畫面會跟著變。
- 圖文選單編輯器修到能完整使用：
  - 上傳圖片後自動讀尺寸當選單尺寸，不符合 LINE 規定的尺寸不收。
  - 存檔前檢查名稱、聊天列 14 字、每個區塊都要設定動作。
  - 「編輯」改成「以此為範本建立新選單」：LINE 的圖文選單建立後不能修改。
- 模擬 LINE 補上：
  - `GET /v2/bot/info`。
  - `invalid` 開頭的 token 一律回 401。
  - 區塊動作的類型和必填欄位檢查（LINE 沒有 `none` 這種類型）。
- 展示資料多兩個排程：
  - 咖啡館：啟動 2 分鐘後換成週年慶選單，10 分鐘後還原。展示時開著畫面就看得到。
  - 選物店：下週的限時特賣。
- 測試增加到 48 個：
  - 排程的領域規則 11 個（含 4 個重疊判斷案例）。
  - 排程執行器 6 個：開始、還原、原本沒有預設、手動改過、錯過、LINE 失敗、重複執行。
  - 端到端 2 個：新使用者走完「新增帳號 → 建立選單 → 排程 → 自動切換 → 還原 → 別人看不到 → 解除綁定」，另一個測刪除選單同步刪本地紀錄。
  - 模擬 LINE 2 個。

**修正（M1 已知問題）**
- 本地紀錄現在存 LINE 的選單 ID（`line_rich_menu_id`），刪除選單會同步刪掉本地紀錄和它的排程。
- 找不到選單回 404（不再是 500）；沒有預設選單時回 200＋`null`（不再當成錯誤）。
- `action_data`、`action_uri`、憑證欄位從 `text` 改成 `nvarchar(max)`，中文不會壞。

**修正（這次發現的）**
- 舊的排程寫入時沒有填帳號 ID（全部是空的 GUID）。
- **M1 的 CI 會失敗**：M1 之後程式預設是展示模式，`dotnet ef` 在設計時也跟著用 SQLite 建模型，所以「migration 跟模型一致」的檢查會失敗，產生的 migration 也會是 SQLite 的型別。
  - 加了 `DesignTimeDbContextFactory`，EF 工具一律用 SQL Server。
  - M1 沒有重跑這項檢查，所以當時沒發現。
- 註冊時可以順便綁官方帳號的那條路徑會跳過 LINE 驗證，已經拿掉。註冊只要基本資料，官方帳號登入後再新增。
- 圖文選單卡片點圖片會誤觸編輯，改成只從選單操作。

**調整**
- 左側選單分成「已完成」和「規劃中」：規劃中的項目照樣顯示（產品藍圖），標「規劃中」、滑過去看說明，但點不進去。原本那些「即將推出」的空頁面和路由都拿掉了。
- 建立圖文選單時順便排程的欄位拿掉了，排程統一走排程 API。
  - 原因：`RichMenuDTO` 會原封不動送給 LINE，裡面混了非 LINE 格式的排程欄位。
- migration：`M2_SchedulingAndAccountManagement`。

**已知限制**
- 排程背景服務假設單機執行：多台同時跑會重複處理。要水平擴充時，再換成有分散式鎖的排程器（Quartz 叢集模式或 Hangfire）。
- Data Protection 的金鑰本身在資料庫裡沒有再加密一層，啟動時會出現 `No XML encryptor configured` 警告。
  - 正式環境建議用 `ProtectKeysWithCertificate` 或 Azure Key Vault 保護金鑰。
  - 展示模式不需要。

### M1 一行啟動（展示模式）

**新增**
- 展示模式（預設）：SQLite 記憶體資料庫＋模擬的 LINE（`FakeLineClient`）＋展示資料，不需要任何帳號。每次啟動都還原成初始狀態。
  - 展示帳號 `demo@lineconsole.dev`／`Demo1234`，兩個官方帳號（咖啡館、選物店），五個圖文選單（附圖片、預設選單）。
  - 展示資料走正式流程建立：用 `AccountManager` 註冊、用 `RichMenuService` 建立選單，等於每次啟動都把主要流程跑一遍。
  - `FakeLineClient` 照 LINE 的端點、回應格式、檢查規則（尺寸、聊天列 14 字、區塊不能超出圖片）、錯誤碼運作。
- 正式模式（`LineConsole:Mode=Live`）：SQL Server，啟動時自動套用 migration。
- 一行指令啟動：`dotnet run --project LineConsole.Server`。第一次會自動建置前端（需要 Node）。
  - 前端建置到後端的 `wwwroot`：同一個程式、同一個網址提供網頁和 API。
- Docker：多階段 `Dockerfile`（Node 建前端 → .NET 發佈 → 只含執行環境、非 root），`docker-compose.yml`（預設展示模式；`--profile live` 加 SQL Server）。
- `GET /api/system/info`：前端用來判斷展示模式。
  - 登入頁顯示展示帳號、可以一鍵帶入。
  - 上方有展示模式提示條。
- 上方的官方帳號下拉選單可以切換帳號。圖文選單頁改用目前的帳號，不再手動輸入 token。
- 測試增加到 27 個：模擬 LINE 的行為 6 個、展示模式端到端 6 個（登入、取選單、越權、401、API 404、前端頁面不用登入）。

**修正**
- 前端頁面（含首頁）被「預設要登入」的授權規則擋住，沒登入會拿到 401。現在前端頁面、Swagger 都不用登入。
- 不存在的 `/api/...` 路徑會回前端的 HTML，現在回 404 JSON。
- `UseDefaultFiles` 跟 `UseStaticFiles` 的順序相反。
- 圖文選單卡片：預設選單的徽章沒有文字；顯示寫死的假日期和「類型：未提供」。改成顯示「預設中」、聊天列文字、尺寸。

**調整**
- 依賴注入整理成 `AddApplication()`、`AddInfrastructure()`。展示、正式模式的差別集中在 `AddInfrastructure`：只換資料庫和 LINE 客戶端。
- Server 不再參考前端的 `.esproj`：建置後端不需要 Node，Docker 的 .NET 階段也不用裝 Node。
- 啟動設定：`demo`（預設，直接提供 wwwroot）、`dev`（用 SpaProxy 開 Vite 熱更新）。
- 刪除 Visual Studio 範本產生的 `Dockerfile`、兩份 `CHANGELOG.md`（只是範本說明）。

### M0 地基

**安全**
- 越權：任何登入的人帶別人的官方帳號 ID 就能操作別人的圖文選單。
  - 現在使用者的請求一律經過 `IOfficialAccountAccess`，只拿得到自己的帳號的 token。
  - 不是自己的帳號回 404，不透露帳號存不存在。
- JWT 簽章金鑰原本寫在 `appsettings.json`，而且已經推上公開 repo，視為外洩。
  - 已經從檔案拿掉，改從環境變數 `Jwt__Key` 或 user-secrets 讀。
  - 舊金鑰作廢（沒有改寫 git 歷史）。
- 預設管理員帳密不再寫死在程式裡。
- 拿掉全開的 CORS。

**順手修正的 bug**（盤點時沒有列出）
1. 登入後呼叫 `login()` 的參數錯誤：把整個回應物件當成一個參數傳，應該傳三個。
2. 圖文選單 API 的路徑多一層 `/api`：實際打到 `/api/api/accounts/...`。
3. 後端的錯誤訊息從來沒顯示過：前端讀 `data.message`，後端的格式是 `data.error.message`。
4. 收到 403（權限不足）也會被登出；現在只有 401 才登出。

**調整**
- 全部專案升級 .NET 10（LTS）。.NET 8 已在 2026-11-10 停止支援。
- 套件版本集中管理，拿掉 ASP.NET Core 2.x 時代的舊套件。
- 修正專案參考路徑大小寫（Linux／Docker 會建置失敗）。
- 上傳檔案的請求模型從應用層搬到 Server，應用層不再依賴 ASP.NET。
- 補上漏掉的 migration；加入 dotnet-ef 本機工具。
- 33 個非 UTF-8 檔案轉成 UTF-8，加 `.editorconfig`。
- 前端：
  - react-day-picker 升到 9。
  - 修正 21 個 TypeScript 錯誤。
  - 共用的 HTTP 客戶端不再依賴 auth 功能。
  - Vite 只在開發伺服器時產生 HTTPS 憑證。
- 新增測試專案和 GitHub Actions。

### 盤點報告的更正（2026-11-24）

- 非 UTF-8 的檔案實際是 **33 個**（32 個 Big5、1 個 UTF-16 的 README），不是報告寫的 42 個。之前用 `file` 指令估算，有誤判。
- 「綁定 LINE 官方帳號」不是完全沒做：**註冊時可以一起綁一個**，只是之後沒有新增、管理帳號的功能。

### M1 時的已知問題（都在 M2 修正）

- 圖文選單的本地紀錄 ID（自己產生的 GUID）跟 LINE 的 ID（`richmenu-…`）對不上，刪除時本地紀錄刪不掉。
- 找不到圖文選單、沒有預設選單時丟 `InvalidOperationException` 或 LINE 的 404，前端會跳錯誤訊息。
- SQL Server 的 `action_data`、`action_uri` 欄位是 `text`（非 Unicode），存中文會壞。要改成 `nvarchar(max)`。
