# 設計決策

每一條：決定、原因、日期。新增的加在最下面。雲端資源的決策在 `DHoper/protogonos-infra` 的 `docs/DECISIONS.md`。

## 2026-12-13 繼續用 .NET 10，不換 Node

- **決定**：後端維持 ASP.NET Core（.NET 10 LTS，支援到 2028-11），前端 React 19＋Vite。
- **原因**：`revamp` 的 M0–M3 已經有完整功能和 88 個自動測試；換語言等於重寫，對付費客戶沒有差別。程式都由 AI 寫，語言不是瓶頸。
- **版本**：所有 NuGet 套件升到最新修補版（10.0.16），用 `CentralPackageTransitivePinningEnabled` 把間接相依也鎖到修好漏洞的版本。

## 2026-12-13 資料庫改用 PostgreSQL

- **決定**：正式環境用 PostgreSQL 17（先裝在共用主機上，之後再搬 AWS RDS）；展示模式和一般測試仍用 SQLite 記憶體資料庫，CI 另外對真的 PostgreSQL 跑一次全部測試。
- **原因**：SQL Server 在 AWS 要另付授權費（最小的也要每月 US$30 以上），PostgreSQL 免授權，可以直接跟程式放同一台主機。
- **細節**：
  - 舊的 SQL Server migration 全部刪掉，重新產生一個 `Initial`（還沒有正式資料，不需要轉換）。
  - PostgreSQL 的 `timestamptz` 只收 UTC 時間：DbContext 統一把時間轉成 UTC 存、讀出來標成 UTC，避免時區錯亂。
  - 只要有設連線字串就用 PostgreSQL；正式模式沒有連線字串直接啟動失敗，不會不小心用到記憶體資料庫。

## 2026-12-13 訪客一定要經過 CloudFront

- **決定**：CloudFront 送出時帶 `X-Origin-Verify`（隨機密鑰，存在 SSM），程式收到沒帶或不對的請求回 403。健康檢查 `/healthz`、`/readyz` 例外（主機自己檢查用）。
- **原因**：主機的固定 IP 是公開的。不鎖的話，攻擊者可以繞過 CloudFront 直接打主機，也能偽造 IP 繞過限流。
- **訪客 IP**：優先讀 CloudFront 的 `CloudFront-Viewer-Address`；沒有的話取 `X-Forwarded-For` 的最後一個（CloudFront 自己加的，前面的可能是偽造的）。只有通過驗證標頭的請求才採用。

## 2026-12-13 限流

- **決定**：用 ASP.NET 內建限流。
  - 登入、註冊：每個 IP 每分鐘 20 次（擋猜密碼）。
  - 其他 API：每個 IP 每分鐘 600 次。
  - LINE Webhook：每個官方帳號每分鐘 3,000 次（LINE 的 IP 是共用的，所以按帳號算，不按 IP）。
  - 網頁、靜態檔不限（CloudFront 會快取）。
- **原因**：單一主機，要避免一個人把整台拖垮。數字可以用 `LineConsole:RateLimit:*` 調整。

## 2026-12-13 機密放 AWS SSM，不放環境變數檔

- **決定**：正式環境設定 `LineConsole__Ssm__Path=/protogonos/lineconsole/prod`，程式啟動時把這個路徑下的參數整包讀成設定（`/Jwt/Key` → `Jwt:Key`）。
- **原因**：機密不會出現在主機的檔案、docker 設定或 GitHub；換密鑰只要改 SSM 再重啟容器。主機的權限只讀得到自己的路徑。

## 2026-12-13 部署：主機自己拉新版

- **決定**：GitHub Actions 在 ARM 機器上建映像（主機是 ARM），推到 ECR 的 `:main` 和 `:<commit>` 兩個標籤；主機每分鐘檢查 `:main`，有新版就換。Actions 最後輪詢 `/api/system/info` 的版本號，確認新版真的上線、資料庫連得上。
- **原因**：GitHub 不需要能連進主機（不用開 SSH、不用存主機金鑰）；部署角色只能推映像，碰不到主機和資料庫。
- **開關**：repo 變數 `DEPLOY_ENABLED=true` 才會部署，AWS 還沒建好前不會亂跑。
- **退版**：在 GitHub revert 那個 commit 推上 main，或在 ECR 把 `:main` 指回舊的 `:<commit>`。

## 2026-12-13 金流用綠界

- **決定**：綠界 ECPay 信用卡定期定額（每月自動扣款）＋ B2C 電子發票。
- **原因**：台灣店家最熟悉、可以開發票；Stripe 在台灣不能直接收款。
- **注意**：綠界的付款結果通知可能重送、順序不定，處理時要驗簽（CheckMacValue）而且同一筆通知處理多次結果一樣。

## 2026-12-13 背景工作先跑在同一個程式裡

- **決定**：排程、Webhook 收件匣、推播都是程式內的背景服務，只跑一個執行個體。
- **原因**：一台主機就夠早期用量，省下佇列服務的費用與複雜度。
- **限制**：不能同時開兩個執行個體（會重複處理）。需要擴充時，先改成用資料庫鎖領工作（`FOR UPDATE SKIP LOCKED`），再考慮拆出獨立的工作程式。M5 寫成 ADR。

## 2026-12-13 資料庫先跟程式放同一台主機，不用 RDS

- **決定**：照 protogonos-infra 原本的規劃（共用 EC2 約 US$22/月），PostgreSQL 用容器跑在同一台主機上。每天台北 02:00 備份到 S3，留 30 天。
- **原因**：還沒有付費客戶，RDS 每月多約 US$21 不划算。
- **代價**：主機壞掉最多掉一天的資料；資料庫更新要自己來。
- **什麼時候搬 RDS**：有付費客戶、或資料重要到不能掉一天時。搬法：停程式 → 從最新備份還原到 RDS → 改 SSM 的連線字串 → 開程式。

