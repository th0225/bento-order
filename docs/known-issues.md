# 已知問題與優化清單

2026-11-24 全面檢視程式碼後整理。高、中、低優先的項目已於同日修正，這裡只列出刻意保留或尚待處理的部分。
修好一項就把它從清單刪掉，並同步更新 `CLAUDE.md` 中受影響的描述。

## 尚待處理

- **明碼密碼相容邏輯**：正式機的所有帳號都改過密碼後，移除 `BentoDbService.VerifyPassword` 中的 `user.PasswordHash == password` 比對。
- **正式機的資料目錄**：程式已支援 `DataDirectory` 設定（見 `Services/AppPaths.cs`），但正式機目前仍沿用舊位置（工作目錄下的 `database/app.db` 與 `wwwroot/menu.jpg`）。建議把資料搬到發佈資料夾之外，並設定 `DataDirectory`。

## 刻意保留

- **餐點名稱以字串存入訂單**（`"A餐"` 等）：改成 ID 會牽涉所有歷史資料。目前由 `BentoDbService` 在改名時一併更新訂單、刪除時檢查今天以後的訂單來維持一致。
- **飯量舊值**：早期訂單的 `Option` 可能是「普」等舊值，沒有改寫資料，由 `RiceOptions.Normalize` 在讀取時轉換。
