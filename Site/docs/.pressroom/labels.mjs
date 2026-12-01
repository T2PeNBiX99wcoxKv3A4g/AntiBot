/**
 * The text of the site, one block per language. The language list comes from these keys, in this
 * order, so adding a block is all it takes to add a language.
 */
export const labels = {
    "en-US": {
        language: "English",
        nav: {
            home: "Home",
            docs: "Documentation",
            version: "Version"
        },
        docs: {
            setup: "Setup",
            reference: "Reference",
            history: "History"
        },
        titles: {Changelog: "Changelog"},
        footer: {
            message: "Released under the MIT License.",
            copyright: "Copyright © 2026-present yukiyosanako / ゆきよさなこ"
        },
        theme: {
            outline: "On this page",
            returnToTop: "Return to top",
            previous: "Previous",
            next: "Next",
            lastUpdated: "Last updated",
            editLink: "Edit this page",
            feedback: "Found a mistake? Open an issue",
            search: "Search",
            searchPlaceholder: "Search the documentation",
            noResults: "No results",
            loading: "Loading…",
            appearance: "Appearance",
            language: "Language",
            menu: "Menu",
            skip: "Skip to content",
            copy: "Copy",
            copied: "Copied",
            notFound: "This page does not exist.",
            backHome: "Back to the start",
            navigateHint: "↑ ↓ to navigate · Enter to open · Esc to close"
        },
        home: {
            tagline: "Keep bots out of your VRChat instance.",
            noteTitle: "A note on detection",
            noteText: "AntiBot targets automated bots that collect data through modified clients. A real person using a modified client can be very hard to tell apart, and a high trust rank does not prove that an account belongs to a human. Treat the score as a hint, not a judgment.",
            download: "Download",
            documentation: "Documentation",
            mainWindow: "The instance list, with a score for every user",
            mainWindowAlt: "The AntiBot instance list",
            whatTitle: "What it does",
            whatText: "AntiBot reads the log VRChat already writes, sees who joins your instance, and scores each new user. Above your threshold it can act before their avatar finishes loading: block them, turn their avatar interactions off, hide their chat box, press Safe Mode over OSC, switch to a low-risk avatar, or close the client.",
            popupTitle: "The account behind a score",
            popupText: "Clicking a user opens the account behind the score: the reasons that added up, and the VRChat profile it read with the stored session.",
            popupCaption: "The account page, with the stored session",
            popupAlt: "The AntiBot account page",
            featuresTitle: "Features",
            features: [
                {
                    name: "Live instance list",
                    text: "Everyone in the instance with trust rank, join time, platform, pronouns and a threat score."
                },
                {
                    name: "Threat scoring",
                    text: "Account age, rank, name patterns and avatar are weighed into a score, and every reason is shown with its own points."
                },
                {
                    name: "Automatic protection",
                    text: "At your threshold, block the user, disable their avatar interactions and hide their chat box. Friends and whitelisted users are never touched."
                },
                {
                    name: "Safe Mode over OSC",
                    text: "Press VRChat's panic button the moment a user crosses the threshold, so every non-friend avatar is replaced at once."
                },
                {
                    name: "Avatar switch",
                    text: "Optionally switch yourself to a low-risk avatar id over OSC. It is not switched back automatically."
                },
                {
                    name: "Friend requests",
                    text: "High-threat friend requests are rejected, and the same moderation actions are applied to the sender."
                },
                {
                    name: "Log viewer",
                    text: "A live, searchable view of VRChat's log, with the join, leave and avatar lines kept readable."
                },
                {
                    name: "Stays local",
                    text: "The log, the database and the settings stay on your PC. Only the VRChat API is called, at the pace it allows."
                }
            ],
            howTitle: "How it works",
            how: [
                "Sign in with your VRChat account. Email codes, 2FA and Windows Hello are supported.",
                "Point AntiBot at VRChat's log folder. It tails the same file VRChat writes, so no plugin is needed.",
                "Set a threshold and pick the actions you want. Nothing happens below it."
            ],
            installTitle: "Install",
            readme: "README",
            platforms: [
                {
                    name: "Windows",
                    note: "x64 installer (.msi)"
                },
                {
                    name: "Fedora",
                    note: "x86_64 (.rpm)"
                },
                {
                    name: "Debian / Ubuntu",
                    note: "amd64 (.deb)"
                },
                {
                    name: "Arch Linux",
                    note: "x86_64 (.pkg.tar.zst)"
                }
            ],
            installWindows: "The build is self-contained: the .NET runtime is bundled. Windows 11 includes the WebView2 runtime; Windows 10 needs it installed first, from [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/).",
            installLinux: "The build is self-contained: the .NET runtime is bundled. Linux needs WebKitGTK 4.1 and the AppIndicator library, which the packages pull in."
        }
    },

    "ja-JP": {
        language: "日本語",
        nav: {
            home: "ホーム",
            docs: "ドキュメント",
            version: "バージョン"
        },
        docs: {
            setup: "セットアップ",
            reference: "リファレンス",
            history: "更新履歴"
        },
        titles: {Changelog: "変更履歴"},
        footer: {
            message: "MIT ライセンスで公開しています。",
            copyright: "Copyright © 2026-present yukiyosanako / ゆきよさなこ"
        },
        theme: {
            outline: "このページ",
            returnToTop: "トップへ戻る",
            previous: "前へ",
            next: "次へ",
            lastUpdated: "最終更新",
            editLink: "このページを編集",
            feedback: "間違いを見つけましたか？Issue を作成",
            search: "検索",
            searchPlaceholder: "ドキュメントを検索",
            noResults: "見つかりませんでした",
            loading: "読み込み中…",
            appearance: "外観",
            language: "言語",
            menu: "メニュー",
            skip: "本文へ移動",
            copy: "コピー",
            copied: "コピーしました",
            notFound: "このページは存在しません。",
            backHome: "最初に戻る",
            navigateHint: "↑ ↓ で移動 · Enter で開く · Esc で閉じる"
        },
        home: {
            tagline: "VRChat のインスタンスにボットを入れない。",
            noteTitle: "判別について",
            noteText: "AntiBot は、改造クライアント経由でデータを収集する自動 BOT を対象にしています。改造クライアントを使っているのが人間の場合、見分けるのは非常に難しく、信頼ランクが高いからといって人間である保証にはなりません。スコアは断定ではなく、あくまで目安として扱ってください。",
            download: "ダウンロード",
            documentation: "ドキュメント",
            mainWindow: "インスタンス内の全員と、それぞれのスコア",
            mainWindowAlt: "AntiBot のインスタンス一覧",
            whatTitle: "できること",
            whatText: "AntiBot は VRChat が書き出しているログを読み、インスタンスに入ってきたユーザーを採点します。しきい値を超えたら、アバターの読み込みが終わる前に行動できます。ブロック、アバター操作の無効化、チャットボックスの非表示、OSC 経由のセーフモード、低リスクなアバターへの切り替え、クライアントの終了などです。",
            popupTitle: "スコアの裏にあるアカウント",
            popupText: "ユーザーをクリックすると、スコアの内訳と、保持しているセッションで VRChat API から取得したプロフィールが開きます。",
            popupCaption: "セッションを保持したアカウントページ",
            popupAlt: "AntiBot のアカウントページ",
            featuresTitle: "機能",
            features: [
                {
                    name: "インスタンスの一覧",
                    text: "インスタンス内の全員を、信頼ランク・参加時刻・プラットフォーム・代名詞・脅威スコアとともに表示します。"
                },
                {
                    name: "脅威スコア",
                    text: "アカウントの年齢、ランク、名前のパターン、アバターを点数化し、理由ごとに加点・減点を表示します。"
                },
                {
                    name: "自動保護",
                    text: "しきい値に達したら、ブロック・アバター操作の無効化・チャットボックスの非表示を行います。フレンドとホワイトリストのユーザーには何もしません。"
                },
                {
                    name: "OSC 経由のセーフモード",
                    text: "しきい値を超えた瞬間に VRChat のパニックボタンを押し、フレンド以外のアバターをまとめて置き換えます。"
                },
                {
                    name: "アバターの切り替え",
                    text: "必要なら OSC で低リスクなアバター ID に切り替えます。自動で元には戻しません。"
                },
                {
                    name: "フレンドリクエスト",
                    text: "脅威の高いフレンドリクエストを拒否し、送信者に同じモデレーション操作を適用します。"
                },
                {
                    name: "ログビューア",
                    text: "VRChat のログをリアルタイムで検索できます。参加・退出・アバターの行は読みやすく表示されます。"
                },
                {
                    name: "ローカルで完結",
                    text: "ログ、データベース、設定は PC の外に出ません。呼び出すのは VRChat API だけで、許容されるペースで行います。"
                }
            ],
            howTitle: "使い方",
            how: [
                "VRChat アカウントでサインインします。メールコード、2FA、Windows Hello に対応しています。",
                "VRChat のログフォルダを指定します。VRChat が書くファイルをそのまま読むので、プラグインは不要です。",
                "しきい値と実行する操作を選びます。しきい値未満では何も起きません。"
            ],
            installTitle: "インストール",
            readme: "README",
            platforms: [
                {
                    name: "Windows",
                    note: "x64 インストーラー (.msi)"
                },
                {
                    name: "Fedora",
                    note: "x86_64 (.rpm)"
                },
                {
                    name: "Debian / Ubuntu",
                    note: "amd64 (.deb)"
                },
                {
                    name: "Arch Linux",
                    note: "x86_64 (.pkg.tar.zst)"
                }
            ],
            installWindows: "ビルドは自己完結型で、.NET ランタイムを同梱しています。Windows 11 には WebView2 ランタイムが含まれています。Windows 10 では [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) から先にインストールしてください。",
            installLinux: "ビルドは自己完結型で、.NET ランタイムを同梱しています。Linux では WebKitGTK 4.1 と AppIndicator ライブラリ が必要で、パッケージが自動的に導入します。"
        }
    },

    "zh-Hans": {
        language: "简体中文",
        nav: {
            home: "首页",
            docs: "文档",
            version: "版本"
        },
        docs: {
            setup: "设置",
            reference: "参考",
            history: "更新记录"
        },
        titles: {Changelog: "更新日志"},
        footer: {
            message: "以 MIT 授权发布。",
            copyright: "Copyright © 2026-present yukiyosanako / ゆきよさなこ"
        },
        theme: {
            outline: "本页内容",
            returnToTop: "返回顶部",
            previous: "上一页",
            next: "下一页",
            lastUpdated: "最后更新",
            editLink: "编辑本页",
            feedback: "发现错误？提交 issue",
            search: "搜索",
            searchPlaceholder: "搜索文档",
            noResults: "没有找到结果",
            loading: "加载中…",
            appearance: "主题",
            language: "语言",
            menu: "菜单",
            skip: "跳到正文",
            copy: "复制",
            copied: "已复制",
            notFound: "此页面不存在。",
            backHome: "返回首页",
            navigateHint: "↑ ↓ 选择 · Enter 打开 · Esc 关闭"
        },
        home: {
            tagline: "把机器人挡在你的 VRChat 实例之外。",
            noteTitle: "关于判别",
            noteText: "AntiBot 主要针对通过改造客户端收集资料的自动机器人。如果使用改造客户端的是真人，通常很难分辨；信任等级高也不代表账号一定属于真人。请把分数当作提示，而不是判定。",
            download: "下载",
            documentation: "文档",
            mainWindow: "实例里的每个人，以及各自的评分",
            mainWindowAlt: "AntiBot 的实例列表",
            whatTitle: "它能做什么",
            whatText: "AntiBot 读取 VRChat 自己写出的日志，看到谁进入了你的实例，并给每个新用户打分。超过阈值时，它能在对方的头像加载完成之前行动：屏蔽、关闭头像交互、隐藏聊天框、通过 OSC 打开安全模式、切换到低风险头像，或者关闭客户端。",
            popupTitle: "评分背后的账号",
            popupText: "点击用户即可打开评分背后的账号：各项加分原因，以及 AntiBot 通过已保存会话从 VRChat API 读到的资料。",
            popupCaption: "保留会话的账号页面",
            popupAlt: "AntiBot 的账号页面",
            featuresTitle: "功能",
            features: [
                {
                    name: "实时实例名单",
                    text: "显示实例里的所有人，以及信任等级、加入时间、平台、代词和威胁分数。"
                },
                {
                    name: "威胁评分",
                    text: "把账号年龄、等级、名字模式和头像换算成分数，每个原因都会单独标出加减分。"
                },
                {
                    name: "自动保护",
                    text: "达到阈值时屏蔽该用户、关闭其头像交互并隐藏聊天框。好友和白名单用户永远不会被处理。"
                },
                {
                    name: "OSC 安全模式",
                    text: "用户超过阈值的瞬间按下 VRChat 的紧急按钮，一次性替换所有非好友的头像。"
                },
                {
                    name: "切换头像",
                    text: "可选：通过 OSC 把自己切换到低风险的头像 ID。不会自动换回。"
                },
                {
                    name: "好友请求",
                    text: "自动拒绝高威胁的好友请求，并对发送者应用同样的处理操作。"
                },
                {
                    name: "日志查看器",
                    text: "实时搜索 VRChat 的日志，加入、离开和头像相关的行会保持易读。"
                },
                {
                    name: "只在本机",
                    text: "日志、数据库和设置都不会离开你的电脑。只会按 VRChat 允许的频率调用它的 API。"
                }
            ],
            howTitle: "怎么用",
            how: [
                "用 VRChat 账号登录。支持邮箱验证码、两步验证和 Windows Hello。",
                "把 AntiBot 指向 VRChat 的日志文件夹。它读取的就是 VRChat 写出的文件，不需要插件。",
                "设定阈值并选择要执行的操作。低于阈值时什么都不会发生。"
            ],
            installTitle: "安装",
            readme: "README",
            platforms: [
                {
                    name: "Windows",
                    note: "x64 安装包 (.msi)"
                },
                {
                    name: "Fedora",
                    note: "x86_64 (.rpm)"
                },
                {
                    name: "Debian / Ubuntu",
                    note: "amd64 (.deb)"
                },
                {
                    name: "Arch Linux",
                    note: "x86_64 (.pkg.tar.zst)"
                }
            ],
            installWindows: "构建版本是自包含的：.NET 运行时已一并打包。Windows 11 已内置 WebView2 运行时；Windows 10 需要先安装，请从 [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) 获取。",
            installLinux: "构建版本是自包含的：.NET 运行时已一并打包。Linux 需要 WebKitGTK 4.1 和 AppIndicator 库，安装包会自动带上。"
        }
    },

    "zh-Hant": {
        language: "繁體中文",
        nav: {
            home: "首頁",
            docs: "文件",
            version: "版本"
        },
        docs: {
            setup: "設定",
            reference: "參考",
            history: "更新紀錄"
        },
        titles: {Changelog: "更新紀錄"},
        footer: {
            message: "以 MIT 授權發布。",
            copyright: "Copyright © 2026-present yukiyosanako / ゆきよさなこ"
        },
        theme: {
            outline: "本頁內容",
            returnToTop: "回到頂部",
            previous: "上一頁",
            next: "下一頁",
            lastUpdated: "最後更新",
            editLink: "編輯本頁",
            feedback: "發現錯誤？提出 issue",
            search: "搜尋",
            searchPlaceholder: "搜尋文件",
            noResults: "沒有符合的結果",
            loading: "載入中…",
            appearance: "主題",
            language: "語言",
            menu: "選單",
            skip: "跳到內容",
            copy: "複製",
            copied: "已複製",
            notFound: "此頁面不存在。",
            backHome: "回到首頁",
            navigateHint: "↑ ↓ 選擇 · Enter 開啟 · Esc 關閉"
        },
        home: {
            tagline: "把機器人擋在你的 VRChat 實例之外。",
            noteTitle: "關於判別",
            noteText: "AntiBot 主要針對透過改造客戶端收集資料的自動機器人。如果使用改造客戶端的是真人，通常很難分辨；信任等級高也不代表帳號一定屬於真人。請把分數當作提示，而不是判定。",
            download: "下載",
            documentation: "文件",
            mainWindow: "實例裡的每個人，以及各自的評分",
            mainWindowAlt: "AntiBot 的實例列表",
            whatTitle: "它能做什麼",
            whatText: "AntiBot 讀取 VRChat 自己寫出的日誌，看到誰進入了你的實例，並替每個新使用者評分。超過閾值時，它能在對方的頭像載入完成之前行動：封鎖、關閉頭像互動、隱藏聊天框、透過 OSC 開啟安全模式、切換到低風險頭像，或關閉客戶端。",
            popupTitle: "評分背後的帳號",
            popupText: "點擊使用者即可打開評分背後的帳號：各項加分原因，以及 AntiBot 透過已儲存工作階段從 VRChat API 讀到的資料。",
            popupCaption: "保留工作階段的帳號頁面",
            popupAlt: "AntiBot 的帳號頁面",
            featuresTitle: "功能",
            features: [
                {
                    name: "即時實例名單",
                    text: "顯示實例裡的所有人，以及信任等級、加入時間、平台、代名詞和威脅分數。"
                },
                {
                    name: "威脅評分",
                    text: "把帳號年齡、等級、名稱模式和頭像換算成分數，每個原因都會單獨標出加減分。"
                },
                {
                    name: "自動保護",
                    text: "達到閾值時封鎖該使用者、關閉其頭像互動並隱藏聊天框。好友和白名單使用者永遠不會被處理。"
                },
                {
                    name: "OSC 安全模式",
                    text: "使用者超過閾值的瞬間按下 VRChat 的緊急按鈕，一次替換所有非好友的頭像。"
                },
                {
                    name: "切換頭像",
                    text: "可選：透過 OSC 把自己切換到低風險的頭像 ID。不會自動換回。"
                },
                {
                    name: "好友邀請",
                    text: "自動拒絕高威脅的好友邀請，並對寄件者套用同樣的處理操作。"
                },
                {
                    name: "日誌檢視器",
                    text: "即時搜尋 VRChat 的日誌，加入、離開和頭像相關的行會保持易讀。"
                },
                {
                    name: "只在本機",
                    text: "日誌、資料庫和設定都不會離開你的電腦。只會依 VRChat 允許的頻率呼叫它的 API。"
                }
            ],
            howTitle: "怎麼用",
            how: [
                "用 VRChat 帳號登入。支援電子郵件驗證碼、兩步驟驗證和 Windows Hello。",
                "把 AntiBot 指向 VRChat 的日誌資料夾。它讀取的就是 VRChat 寫出的檔案，不需要外掛。",
                "設定閾值並選擇要執行的操作。低於閾值時什麼都不會發生。"
            ],
            installTitle: "安裝",
            readme: "README",
            platforms: [
                {
                    name: "Windows",
                    note: "x64 安裝程式 (.msi)"
                },
                {
                    name: "Fedora",
                    note: "x86_64 (.rpm)"
                },
                {
                    name: "Debian / Ubuntu",
                    note: "amd64 (.deb)"
                },
                {
                    name: "Arch Linux",
                    note: "x86_64 (.pkg.tar.zst)"
                }
            ],
            installWindows: "建置版本是自包含的：.NET 執行階段已一併打包。Windows 11 已內建 WebView2 執行階段；Windows 10 需要先安裝，請從 [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) 取得。",
            installLinux: "建置版本是自包含的：.NET 執行階段已一併打包。Linux 需要 WebKitGTK 4.1 與 AppIndicator 函式庫，套件會自動帶入。"
        }
    },
};
