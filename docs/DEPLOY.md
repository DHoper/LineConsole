# 部署與上線步驟

第一次上線照順序做一次；之後每次推到 `main` 會自動部署。

## 第一次上線

### 1. 建雲端資源（你核准）

`DHoper/protogonos-infra` 的分支 `infra/lineconsole` 推上去後，GitHub 會寄信請你核准。
核准後大約 15 分鐘建好（資料庫最慢）。打開那次 Actions 執行的「套用」步驟，最後的 `Outputs:` 會列出：

- `app_host.public_ip`：主機固定 IP
- `lineconsole.cloudfront_host`：像 `dxxxxxxxx.cloudfront.net`
- `lineconsole.ses_dkim_tokens`：3 串寄信驗證用的代碼

### 2. Cloudflare 加 DNS（全部灰色雲朵，DNS only）

| 名稱 | 類型 | 內容 |
|---|---|---|
| `origin-lineconsole` | A | `app_host.public_ip` |
| `lineconsole` | CNAME | `lineconsole.cloudfront_host` |
| `<代碼>._domainkey`（3 筆，每個代碼一筆） | CNAME | `<代碼>.dkim.amazonses.com` |

加完記得同步更新 protogonos-infra 的 `docs/RUNBOOK.md` 表格。

### 3. 程式合併到 main

這個分支（含 `revamp` 的 M0–M4）合併進 `main`。AWS 只接受 `main` 分支部署。

### 4. 自動部署

已經打開（2026-12-14 拿掉了 `DEPLOY_ENABLED` 開關）：CI 在 `main` 通過就自動建映像、推到 ECR，主機一分鐘內換上。
要手動重跑：Actions → Deploy → Run workflow（選 `main`）。

### 5. 確認

- 打開 https://lineconsole.protogonosstudio.com/readyz ，看到 `Healthy` 表示程式和資料庫都正常。
- **建平台管理員帳號（一定要做）**：正式環境預設「只開放受邀的人註冊」，所以第一個帳號要用設定建。AWS 主控台 → Systems Manager → 參數存放區，在 `/protogonos/lineconsole/prod/Seed/` 下建 `AdminEmail`（字串，你自己的 Email）和 `AdminPassword`（SecureString，至少 8 個字元、要有數字），再重啟容器（RUNBOOK「換機密」那段）。程式啟動時會建好這個帳號。
- 用這個帳號登入，左邊選單最下面有「平台管理」→「開店邀請」，輸入對方的 Email 寄邀請信；對方點信裡的連結就能註冊。
- 之後想開放任何人註冊：在同一個地方建 `/protogonos/lineconsole/prod/LineConsole/Registration/InviteOnly`，值 `false`，重啟容器。

### 6. 寄信

- SES 主控台確認網域變成「已驗證」（DNS 加好後幾分鐘到幾小時）。
- 申請離開沙盒（SES → 帳戶儀表板 → 請求生產存取）。沒申請前只能寄給驗證過的信箱。

### 7. AI 客服（會花錢，要開才做）

沒做這步，AI 客服在畫面上顯示「還沒開放」，其他自動回覆（歡迎、關鍵字、營業時間外）照常可以用。預設用 DeepSeek。

1. 到 DeepSeek 開放平台（你其他網站用的那個帳號就可以）**儲值**。DeepSeek 是先儲值再扣款，餘額用完 AI 就先停，不會欠一大筆。
2. **替 LineConsole 另建一把 API 金鑰**（不要跟其他網站共用，這樣看得出各自用了多少，出事時也可以只停這一把）。
3. AWS 主控台 → Systems Manager → 參數存放區，建 `/protogonos/lineconsole/prod/LineConsole/Ai/DeepSeek/ApiKey`，類型 **SecureString**，值是金鑰。
4. （選用）同一個路徑下可以再建（字串）：
   - `LineConsole/Ai/DeepSeek/Model`：換 DeepSeek 的模型，例如 `deepseek-v4-pro`（比較貴）。不建就用 `deepseek-flash`。
   - `LineConsole/Ai/MonthlyLimit`：每個工作區每月 AI 回覆次數，預設 500。
   - `LineConsole/Ai/PerFriendHourlyLimit`：同一位客人每小時次數，預設 10。
5. 重啟容器（RUNBOOK「換機密」那段），自動回覆頁的 AI 分頁就能開了。

**想改用 Claude**：到 Anthropic Console 儲值、設每月花費上限、建金鑰，放到 `LineConsole/Ai/Claude/ApiKey`（SecureString），再建 `LineConsole/Ai/Provider` = `Claude`（字串），重啟容器。要換回 DeepSeek 就把 `Provider` 刪掉或改成 `DeepSeek`。`Provider` 打錯字的話程式會直接啟動失敗，日誌寫得很清楚。

## 平常的部署

推到 `main` → CI（建置、單元/整合測試、PostgreSQL 測試、端對端測試）→ 全部通過 → Deploy：

1. 在 ARM 機器上建映像，版本號 = commit 前 12 碼。
2. 推到 ECR：`:<版本號>` 和 `:main`。
3. 主機一分鐘內拉到新版、換掉容器（約 5–10 秒中斷）。
4. Actions 等到 `/api/system/info` 回報新版本號，再確認 `/readyz` 正常。10 分鐘內沒換上就標紅色失敗。

資料庫結構有變（新 migration）時，程式啟動會自動套用。**改 migration 前先想好能不能往回相容**：新版啟動、舊版還沒停的幾秒內，兩版會同時碰到資料庫。

## 出事時

| 狀況 | 先看哪裡 |
|---|---|
| Deploy 標紅色 | CloudWatch 日誌群組 `/protogonos/lineconsole`，看程式啟動錯誤 |
| 網站 502/503 | 程式掛了或還在啟動：同上；主機上 `docker compose ps`（RUNBOOK 有登入方式） |
| 網站 503，但 `docker ps` 顯示 lineconsole 容器「Up」 | 程式其實已經崩潰（日誌最後是 `Unhandled exception`），只是沒結束。主機的 compose 有 `init: true` 時不會這樣（2026-12-14 加的）；萬一又發生，`docker top protogonos-lineconsole-1` 看 CPU 是不是 99%，修好原因後重開容器 |
| 日誌寫 `not authorized to perform: ssm:GetParametersByPath` | 主機權限要同時列 `parameter/protogonos/lineconsole/prod` 和 `.../prod/*`（protogonos-infra 的 `app_host_lineconsole`；2026-12-14 補過） |
| 網站 403「請透過正式網址連線」 | CloudFront 的驗證標頭和 SSM 的 `OriginSecret` 對不上 |
| `/readyz` 不是 Healthy | 資料庫連不上：主機上 `docker compose ps` 看 postgres 是否 healthy；CloudWatch `/protogonos/host` 的 postgres 日誌 |
| 推播的圖片 LINE 抓不到、編輯器裡圖片破圖 | 圖片在 S3 bucket `dhoper-lineconsole-media` 的 `media/{id}`，經 CloudFront `/media/*` 給。SSM 一定要有 `LineConsole/Media/Bucket`（沒有的話程式會直接啟動失敗，日誌寫得很清楚）；再看 CloudWatch `/protogonos/lineconsole` 有沒有 S3 權限錯誤（主機的權限在 protogonos-infra 的 `app_host_lineconsole`） |
| 推播一直停在「發送中」 | 結果頁會寫原因；LINE 暫時失敗會自動重試約 1 小時。CloudWatch 搜 `broadcast.send` |
| 客人傳訊息沒有自動回覆 | 自動回覆頁的「回覆紀錄」會寫原因（例如「回覆期限已過」「AI 客服已關閉」）。完全沒有紀錄的話是 Webhook 沒進來：概覽頁看 Webhook 狀態、LINE Developers 的 Webhook 有沒有開 |
| 客人收到兩份歡迎訊息或回覆 | LINE 官方帳號管理後台自己的「自動回應訊息」「加入好友的歡迎訊息」沒關，請店家關掉 |
| AI 客服顯示「還沒開放」 | SSM 沒有目前那一家的金鑰（預設 `LineConsole/Ai/DeepSeek/ApiKey`；`Provider` 設成 Claude 的話是 `LineConsole/Ai/Claude/ApiKey`），或建了之後沒重啟容器（第 7 步） |
| AI 回覆紀錄寫「AI 服務暫時沒有回應」 | CloudWatch `/protogonos/lineconsole` 搜 `DeepSeek API`（改用 Claude 的話搜 `Claude API`），看狀態碼：**402 儲值餘額用完了**（到 DeepSeek 儲值）、401 金鑰錯或被停用、429 太頻繁、5xx 對方故障（會自動重試一次） |
| 資料不見、要還原 | protogonos-infra 的 `docs/RUNBOOK.md`「資料庫還原」：從 S3 每天的備份還原 |
| 要退回上一版 | GitHub revert 那個 commit 推上 main；急的話在 ECR 把 `:main` 標籤指回上一個版本號 |
