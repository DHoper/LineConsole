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

### 4. 開啟自動部署

GitHub → LineConsole repo → Settings → Secrets and variables → Actions → **Variables** →
New repository variable：名稱 `DEPLOY_ENABLED`，值 `true`。

再到 Actions → Deploy → Run workflow（選 `main`）跑第一次。之後每次 CI 在 `main` 通過就自動部署。

### 5. 確認

- 打開 https://lineconsole.protogonosstudio.com/readyz ，看到 `Healthy` 表示程式和資料庫都正常。
- 打開首頁註冊第一個帳號。
- （選用）想要有管理員帳號：AWS 主控台 → Systems Manager → 參數存放區，在 `/protogonos/lineconsole/prod/Seed/` 下建 `AdminEmail`（字串）和 `AdminPassword`（SecureString），再重啟容器（RUNBOOK「換機密」那段）。

### 6. 寄信

- SES 主控台確認網域變成「已驗證」（DNS 加好後幾分鐘到幾小時）。
- 申請離開沙盒（SES → 帳戶儀表板 → 請求生產存取）。沒申請前只能寄給驗證過的信箱。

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
| 網站 403「請透過正式網址連線」 | CloudFront 的驗證標頭和 SSM 的 `OriginSecret` 對不上 |
| `/readyz` 不是 Healthy | 資料庫連不上：主機上 `docker compose ps` 看 postgres 是否 healthy；CloudWatch `/protogonos/host` 的 postgres 日誌 |
| 推播的圖片 LINE 抓不到、編輯器裡圖片破圖 | 圖片在 S3 bucket `dhoper-lineconsole-media` 的 `media/{id}`，經 CloudFront `/media/*` 給。SSM 一定要有 `LineConsole/Media/Bucket`（沒有的話程式會直接啟動失敗，日誌寫得很清楚）；再看 CloudWatch `/protogonos/lineconsole` 有沒有 S3 權限錯誤（主機的權限在 protogonos-infra 的 `app_host_lineconsole`） |
| 推播一直停在「發送中」 | 結果頁會寫原因；LINE 暫時失敗會自動重試約 1 小時。CloudWatch 搜 `broadcast.send` |
| 資料不見、要還原 | protogonos-infra 的 `docs/RUNBOOK.md`「資料庫還原」：從 S3 每天的備份還原 |
| 要退回上一版 | GitHub revert 那個 commit 推上 main；急的話在 ECR 把 `:main` 標籤指回上一個版本號 |
