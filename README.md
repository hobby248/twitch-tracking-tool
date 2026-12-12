# Twitch 追台工具

Windows 多台直播追蹤工具，支援自由排版、觀看時間統計、開台通知及系統匣背景播放。

## 下載

[下載最新版](https://github.com/hobby248/twitch-tracking-tool/releases/latest)

目前版本：v1.4.4。請下載 `Twitch-Tracking-Tool-v1.4.4-Windows-x64.zip`，完整解壓後執行 `Twitch 追台工具.exe`，保留同目錄的其他檔案與資料夾。

需使用 Windows 10／11（64 位元），並安裝 Microsoft Edge WebView2 Runtime。

## 使用

1. 開啟程式，從右下角系統匣圖示開啟「設定」。
2. 點選「登入」，完成 Twitch 登入與授權。
3. 加入台主並調整追蹤順序，即可在程式內觀看。

按關閉可選擇縮至系統匣或結束程式，並記住選擇。

多台預設優先使用 160p，放大時恢復原畫質。可在設定中調整聊天歷史上限、7TV 表情動畫及多台省記憶體模式。

## 更新

已有程式內更新功能的版本，可在設定按「檢查更新」，或開啟「自動更新」（預設關閉）。更新會重新啟動並短暫中斷播放，保留登入、追蹤清單、觀看紀錄及現有擴充功能；新版啟動時會補上或更新內建 7TV，替換前保留備份；其他擴充功能不更動，較新 7TV 不降版。

初次安裝或沒有更新功能的舊版，請下載完整包。手動更新前先從系統匣結束舊版，不要刪除原有資料或自訂快取目錄。

發布包不包含個人 Access Token、Cookie、追蹤清單或測試快取。內建的 Twitch Client ID 為共用公開識別碼，並非個人 Token。

## 授權

本專案由 hobby248 擁有著作權的原始碼採用 [MIT 授權](LICENSE)。隨附的 7TV、Microsoft WebView2 等第三方元件及其商標不在本授權範圍內，適用各自的條款。

## Code signing policy

目前 v1.4.4 尚未由 SignPath Foundation 簽署。[簽署計畫](CODE_SIGNING.md) · [隱私政策與移除方式](PRIVACY.md)

## 從原始碼建置簽署候選版

在全新的 Windows x64 工作目錄，使用 PowerShell 7 與 .NET Framework 4.x 編譯器執行 `pwsh -File ./signpath/build.ps1`。腳本會下載並驗證 WebView2 SDK，將兩個未簽署的執行檔放在 `dist/signpath/unsigned`。

已發布的 v1.4.4 包含 7TV。公開建置的候選版不內嵌 7TV，會沿用已有的擴充功能。全新安裝候選版時需另行安裝 7TV。
