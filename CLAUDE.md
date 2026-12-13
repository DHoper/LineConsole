# LineConsole

LINE 官方帳號管理平台（付費 SaaS）。使用者是初學者，跟他說明時用白話繁體中文，不要丟術語。

## 先讀

- `docs/STATUS.md`：現在做到哪、下一步、卡在誰身上
- `docs/PLAN.md`：要做成什麼樣子、里程碑、收費方案、費用
- `docs/DECISIONS.md`：為什麼這樣設計
- `docs/DEPLOY.md`：怎麼上線、怎麼部署、出事看哪裡

## 規則

1. **雲端資源不在這個 repo。** 主機、資料庫、CloudFront、SSM 參數都在 `DHoper/protogonos-infra` 的 Terraform，照那邊的 CLAUDE.md（開 `infra/<主題>` 分支、花錢要核准）。這個 repo 只放程式和 CI。
2. **不要直接改雲端**（AWS CLI、MCP 建改刪都不行），只讀查詢可以。
3. **機密不進 repo。** 正式環境的機密在 SSM `/protogonos/lineconsole/prod/*`。
4. **每個里程碑一次 commit**，同時更新 `CHANGELOG.md`、`docs/STATUS.md`（整份重寫）。
5. **改資料庫結構要產生 migration**，並確認 `dotnet ef migrations has-pending-model-changes` 沒有遺漏；正式環境啟動時自動套用，要能跟上一版同時跑幾秒。
6. **測試要兩種資料庫都過**：一般 `dotnet test` 用 SQLite；設 `LINECONSOLE_TEST_POSTGRES=<連線字串>` 再跑一次用 PostgreSQL（每個測試主機建自己的資料庫）。

## 指令

| 做什麼 | 指令 |
|---|---|
| 展示模式啟動 | `dotnet run --project LineConsole.Server` |
| 測試（SQLite） | `dotnet test --solution LineConsole.sln` |
| 測試（PostgreSQL） | `LINECONSOLE_TEST_POSTGRES="Host=localhost;Username=...;Password=..." dotnet test --solution LineConsole.sln` |
| 新增 migration | `dotnet tool restore`，再 `dotnet ef migrations add <名稱> -p LineConsole.Infrastructure -s LineConsole.Server -o Data/Migrations` |
| 前端型別檢查 | 在 `lineconsole.client` 執行 `npx tsc -b` |

## 架構速覽

- 後端 .NET 10：`LineConsole.Domain` → `Application` → `Infrastructure`（EF Core、LINE、Identity）→ `Server`（API、中介層、前端靜態檔）。
- 前端 `lineconsole.client`：React 19＋Vite＋Ant Design 6（繁中、主題在 `src/libs/ui/theme.ts`；每頁用 `src/components/Page.tsx` 包，清單用 `ResponsiveTable`，手機自動變卡片），建置後放進 `LineConsole.Server/wwwroot`。
- 模式：`Demo`（模擬 LINE＋展示資料）、`Live`（真的 LINE＋PostgreSQL 必填）。
- 正式環境：CloudFront → 主機 Caddy → 容器 :8080 → 同一台主機上的 PostgreSQL 容器（每天備份到 S3）。程式只接受帶 `X-Origin-Verify` 的請求（`Security/EdgeProxyMiddleware.cs`）。
