# 🍱 便當訂餐系統 (Bento Order System)

公司內部的便當訂餐系統。員工在月曆上選每天的餐點，09:00 截止；系統自動把當日統計推播到 LINE 群組，並在每月結算時產生 Excel 登記表。

**目錄**：[功能](#功能) ・ [自動排程](#自動排程) ・ [開發](#開發) ・ [部署](#部署) ・ [首次設定](#首次設定) ・ [安全性](#安全性) ・ [其他文件](#其他文件)

## 功能

### 員工

| 功能 | 說明 |
|---|---|
| 月曆訂餐 | 選好餐點就自動儲存。每天可訂一到兩份，每份可選飯量（正常、不要飯、飯多、飯少） |
| 批次訂餐 | 把同一種餐點一次套用到本月指定的星期幾 |
| 未訂提醒 | 還沒訂的日子以橘色框標示，並顯示本月還有幾天未訂 |
| 每月菜單 | 隨時查看各月份的菜單圖片 |
| 手機版、暗色模式 | 手機上改為條列式月曆；暗色模式可手動切換或跟隨系統 |

當天 09:00 以後不能再修改當天的訂單。週末與國定假日不開放，管理員開放的補班日除外。

### 管理員

| 頁面 | 用途 |
|---|---|
| 使用者管理 | 新增、刪除使用者，重設密碼（同時解除登入鎖定） |
| 餐點統計 | 每日各餐點數量、自訂區間的總份數、下載便當登記表 |
| 餐點管理 | 查看每個人的訂餐狀態、篩選未訂的人，補登或修改訂單（不受截止時間限制） |
| 餐點種類 | 新增、改名、排序、刪除。改名會一併更新歷史訂單 |
| 日期鎖定 | 鎖定或開放某一天，或匯入政府辦公日曆的國定假日與補班日 |
| 菜單管理 | 依月份上傳菜單圖片 |
| 系統設定 | LINE 推播、登記表的廠商名稱與單價 |
| 資料備份 | 立即備份、下載備份檔 |

### 便當登記表（Excel）

一年一個檔案，每月一張工作表，期間是上月 26 日到當月 25 日。

- 事後補登訂單時，在「餐點統計」重新產生該月份，其他月份不受影響。
- 更改廠商或單價只影響之後產生的工作表。換廠商時，請等 26 日產生完上個月的表再改。
- 「加班」欄需要人工填寫，系統沒有加班便當的訂單。

## 自動排程

時間一律是台灣時間，不受伺服器時區影響。

| 時間 | 工作 |
|---|---|
| 每天 03:00 | 備份資料庫、菜單與登記表，保留 30 天 |
| 每天 09:05 | 推播當日統計到 LINE（週末沒有人訂餐時不送） |
| 每月 26 日 00:30 | 產生剛結束月份的便當登記表；停機錯過時，下次啟動會補上 |
| 每月 28 日 08:50 | 推播「完成下個月訂餐」提醒到 LINE |

## 開發

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，不需要 Node.js 或另外安裝資料庫。

```bash
dotnet watch          # 啟動，http://localhost:5045，存檔後自動重新載入
dotnet test           # 執行測試
```

- 預設帳號 `admin` / `admin`，第一次登入後必須修改密碼。
- 資料存在 `database/`，第一次啟動時自動建立。刪除這個資料夾就能重置所有資料。
- 修改資料表後要產生 migration：

  ```bash
  dotnet tool install --global dotnet-ef --version "10.*"   # 只需安裝一次
  dotnet ef migrations add <名稱>
  ```

使用的技術：Blazor Web App（Interactive Server）、MudBlazor 9、EF Core 10 + SQLite、ClosedXML、LINE Messaging API、xUnit。

修改程式前，請先看 [CLAUDE.md](CLAUDE.md) 的架構說明與程式規則。

## 部署

以下以 Linux + systemd + nginx 為例，路徑與帳號請依實際環境調整。

1. **安裝執行環境**：主機需要 ASP.NET Core Runtime 10.0.16 以上（較舊的 10.0 版有[已知漏洞](https://github.com/advisories/GHSA-rqwp-67g9-2w53)）。用 `dotnet --list-runtimes` 確認。

2. **發佈**：

   ```bash
   dotnet publish bento-order.csproj -c Release -o ./publish
   ```

3. **設定服務**：用 `DataDirectory` 把資料放在發佈資料夾之外，更新程式時才不會覆蓋到資料。

   ```ini
   [Service]
   WorkingDirectory=/opt/bento-order
   ExecStart=/usr/bin/dotnet bento-order.dll
   User=bento
   Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
   Environment=DataDirectory=/var/lib/bento-order
   Restart=always
   ```

   `DataDirectory` 必須屬於執行服務的帳號，否則啟動時會出現 `attempt to write a readonly database`。裡面會有：

   | 路徑 | 內容 |
   |---|---|
   | `app.db` | 資料庫 |
   | `menus/` | 每月菜單 |
   | `registers/` | 便當登記表 |
   | `backups/` | 每日備份 |

4. **設定 nginx**：必須轉送 WebSocket，否則畫面會頻繁斷線。

   ```nginx
   location / {
       proxy_pass http://127.0.0.1:5000;
       proxy_http_version 1.1;
       proxy_set_header Upgrade $http_upgrade;
       proxy_set_header Connection "upgrade";
       proxy_set_header Host $host;
       proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
       proxy_set_header X-Forwarded-Proto $scheme;
       proxy_read_timeout 300s;
   }
   ```

   少了 `X-Forwarded-For`，所有人會被當成同一個 IP，共用登入次數限制。

更新版本時，發佈新檔案後重新啟動服務即可，資料庫會自動升級。更新前建議先在「資料備份」頁備份一次。

> 從沒有設定 `DataDirectory` 的舊版本改用時，要先停止服務，把原本 `database/` 裡的所有檔案移到新位置，否則會從空的資料庫開始。

## 首次設定

1. 用 `admin` / `admin` 登入並修改密碼。建議再建立第二個管理員，其中一人忘記密碼時才有人能重設。
2. **系統設定**：填入 LINE Messaging API 的 Channel Access Token 與群組 ID，按「手動發送」測試（會實際送出訊息）。確認登記表的廠商名稱與單價。
3. **餐點種類**：確認可選的餐點，依需要新增或改名。
4. **日期鎖定**：匯入當年度的國定假日，之後每年匯入一次。
5. **菜單管理**：上傳當月菜單。
6. **使用者管理**：建立員工帳號。

## 安全性

- 密碼至少 8 個字元，以雜湊儲存。
- 同一個帳號連續登入失敗 5 次會鎖定 15 分鐘；同一個 IP 每 5 分鐘最多嘗試 10 次。
- 改密碼或重設密碼後，該帳號在所有裝置上的登入都會失效。
- 登入頁沒有自助重設，忘記密碼時請管理員重設。

檢查套件漏洞：

```bash
dotnet list package --vulnerable --include-transitive
```

這個指令只檢查專案的套件，主機上的 .NET 執行環境要另外更新。

## 其他文件

- [備份與還原](docs/backup-restore.md)
- [已知問題](docs/known-issues.md)
- [架構與開發規則](CLAUDE.md)
