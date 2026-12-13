# 現況（每個會話結束前整份重寫）

更新：2026-12-13

## 程式

- 分支 `claude/clever-hopper-23di4o` = `revamp`（M0–M3）＋ `main` 的 robots.txt/_headers ＋ **M4 正式環境地基**。還沒合併進 `main`。
- 測試：88 個（SQLite），同一套也在 PostgreSQL 17 上跑過全部通過；CI 兩種都跑。
- 功能：註冊登入、多個官方帳號、圖文選單＋排程、Webhook、好友名單、概覽儀表板。展示模式可以一行指令啟動。

## 雲端

- 還沒有任何 LineConsole 的雲端資源。
- 藍圖在 `DHoper/protogonos-infra` 分支 `infra/lineconsole`（共用主機 EC2 t4g.small，PostgreSQL 裝在上面、每天備份到 S3；加上 CloudFront、ECR、S3、SES），約 US$22–23/月。主機上的設定在本機用 Docker 預演過（程式連資料庫、備份還原都正常）。**等使用者同意後推上去、核准。**
- 自動部署 `.github/workflows/deploy.yml` 已寫好，repo 變數 `DEPLOY_ENABLED` 還沒設，所以不會跑。

## 下一步

1. M5 AWS 上線：照 [DEPLOY.md](DEPLOY.md)。
2. M6 SaaS 帳號基礎（工作區多租戶、團隊、Email 驗證、新手引導自動設定 Webhook）。
3. 之後依 [PLAN.md](PLAN.md) 的 M7–M11。

## 使用者待辦（只有本人能做）

- 同意並核准 `infra/lineconsole`；Cloudflare 加 DNS；設 `DEPLOY_ENABLED`。
- 決定預算警示（目前 US$20/月）要不要調高。
- AWS 免費方案 2027-01-16 到期前升級付費。
- 綠界特約商店申請（M10 前）。
