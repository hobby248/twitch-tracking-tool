# Code signing policy

目前的 v1.4.4 未由 SignPath Foundation 簽署。下列內容為申請方案，尚未獲核准。

預計採用的簽署服務（核准後適用）

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## 簽署分工

- 作者與程式碼審查者：[hobby248](https://github.com/hobby248)
- 簽署核准者：[hobby248](https://github.com/hobby248)

參與者須在 GitHub 及 SignPath 啟用多因素驗證。外部貢獻合併前須由維護者審查。每次正式簽署須由核准者核對提交、建置來源、版本和檔案清單，並在 SignPath 手動核准。

僅從公開儲存庫的 main 分支以 GitHub Actions 建置。送簽範圍限於本專案的 Twitch 追台工具.exe 及 TwitchUpdater.exe。第三方 DLL、WebView2 Runtime、7TV 與其他擴充不送簽。簽署候選版不含 7TV 程式碼，不會刪除使用者已安裝的擴充。只有在簽章、時間戳記與版本驗證通過後才可將檔案標示為已簽署。

[隱私政策與移除方式](PRIVACY.md)
