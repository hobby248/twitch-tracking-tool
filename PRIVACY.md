# 隱私政策與移除方式

Twitch 追台工具是 Windows 桌面程式，沒有專案自建的遠端帳號服務。

- 登入與追蹤。程式使用 Twitch OAuth 或使用者提供的 Token，透過本機服務或直接連線向 Twitch 驗證登入，傳送追蹤的頻道名稱以查詢台主及直播狀態。登入後會在背景定期查詢，即使設定頁已關閉。可清除 Token 停止授權查詢。清除 Token 不會登出 WebView2 中的網站。
- 直播與聊天室。開啟頻道會載入 Twitch 網站、媒體和聊天室。網站可接收 IP、Cookie 與互動內容。安裝 7TV 或其他擴充後，擴充可依權限讀取頁面並連線至其服務。請勿載入不信任的擴充。
- 版本更新。手動檢查或啟用自動更新時，程式向 GitHub 查詢版本及下載檔案。可關閉自動更新。WebView2 Runtime 的診斷及更新另依 Microsoft 設定。
- 本機資料。追蹤清單與登入 Token 存在本機 WebView2 儲存空間，設定、Cookie、觀看紀錄與快取可能位於 %LOCALAPPDATA%\TwitchPin、使用者設定的資料目錄或可攜版 Data。請勿公開這些目錄。匯出的追蹤清單可能包含頻道與偏好，由使用者決定是否分享。
- 移除。從系統匣結束程式，再刪除解壓縮的程式資料夾。若要保留擴充、備份或可攜版 Data，請先另行保存。要移除本機資料，請確認專用資料夾位置並備份後再刪除，勿刪除共用目錄。可在 Twitch 帳號的連結設定撤銷授權。

第三方隱私政策：[Twitch](https://legal.twitch.com/en/legal/privacy-notice/)、[7TV](https://7tv.app/privacy)、[GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement)、[Microsoft](https://privacy.microsoft.com/privacystatement)。

聯絡方式：[GitHub Issues](https://github.com/hobby248/twitch-tracking-tool/issues)。請勿在公開問題中附上 Token、Cookie 或個人資料。
