namespace InterdimensionalLink
{
    // The transport tests run without the game's localization assembly.
    internal static class L
    {
        static string language = "en";

        internal static void SetLanguage(string code)
        {
            language = (code ?? "").Split('_', '-')[0].ToLowerInvariant();
        }

        static string Pick(string en, string zh, string ko, string ru, string ja)
        {
            switch (language)
            {
                case "zh": return zh;
                case "ko": return ko;
                case "ru": return ru;
                case "ja": return ja;
                default: return en;
            }
        }

        public static string Name => Pick("Interdimensional Link", "异维连接器", "차원 연결기", "Межмировая связь", "次元コネクター");
        public static string Teleporter => Pick("Interdimensional Teleporter", "异维传送装置", "차원 전송 장치", "Межмировой телепорт", "次元転送装置");
        public static string TeleporterEffect => Pick("Pair two teleporters. Select a Duplicant to walk here and join the other colony. Equipment stays behind.", "与对方的异维传送装置配对。选中的复制人会走到这里，随后加入对方殖民地。装备留在原地。", "전송 장치를 연결하면 선택한 복제체가 여기로 걸어와 상대 기지로 이동합니다. 장비는 남습니다.", "Соедините два телепорта. Выбранный дубликант подойдёт сюда и перейдёт в другую колонию без снаряжения.", "装置を接続すると、選んだ複製人間がここに来て相手のコロニーに移籍します。装備は残ります。");
        public static string GateHelp => Pick("Find a matching teleporter. Only pair with trusted players. Duplicants include save data.", "仅与同版异维传送装置配对。复制人含存档数据，请只连接可信玩家。", "같은 버전의 전송 장치만 연결됩니다. 저장 데이터가 포함되므로 신뢰하는 상대만 수락하세요.", "Нужен телепорт той же версии. Дубликанты содержат данные сохранения. Доверяйте только знакомым игрокам.", "同じバージョンの転送装置を探します。セーブデータを含むため、信頼できる相手とのみ接続してください。");
        public static string SendDupe => Pick("Send Duplicant", "传送复制人", "복제체 전송", "Отправить дубликанта", "複製人間を転送");
        public static string PrevDupe => Pick("Previous", "上一位", "이전", "Предыдущий", "前の人");
        public static string NextDupe => Pick("Next", "下一位", "다음", "Следующий", "次の人");
        public static string FoundGates => Pick("Available teleporters", "可用传送装置", "전송 장치", "Телепорты", "転送装置");
        public static string NoGates => Pick("No compatible teleporters", "未找到同版空闲传送装置", "연결 가능한 전송 장치 없음", "Нет доступных телепортов", "転送装置が見つかりません");
        public static string ConfirmDupe => Pick("Confirm transfer", "确认送往对方殖民地", "전송 확인", "Подтвердить отправку", "相手へ転送する");
        public static string Walking => Pick("Going to teleporter", "正前往传送装置", "장치로 이동 중", "Идёт к телепорту", "装置に移動中");
        public static string NoDupe => Pick("No available Duplicants", "本星球没有可传送的复制人", "전송 가능한 복제체 없음", "Нет доступных дубликантов", "転送できる複製人間がいません");
        public static string Unreachable => Pick("Check route and teleporter", "请检查路径和传送装置状态", "경로와 장치를 확인하세요", "Проверьте путь и телепорт", "経路と装置を確認してください");
        public static string LastDupe => Pick("Keep one Duplicant here", "殖民地至少保留一名复制人", "복제체 한 명은 남겨 두세요", "Оставьте одного дубликанта", "複製人間を1人残してください");
        public static string PassengerFailed => Pick("Duplicant transfer failed", "复制人传送失败", "복제체 전송 실패", "Ошибка переноса дубликанта", "複製人間の転送失敗");
        public static string Description => Pick("Link two colonies over LAN or Steam.", "通过局域网或 Steam 连接两座殖民地。", "LAN 또는 Steam으로 두 기지를 연결합니다.", "Соединяет две колонии по локальной сети или Steam.", "LAN または Steam で2つのコロニーを接続します。");
        public static string Effect => Pick("Inputs on the left, outputs on the right. From top to bottom: power, gas, liquid and solids. End a line at a port to transfer. Lines that continue past it bypass the link.", "左进右出，从上到下为电力、气体、液体和固体。管线接到端口即可收发，穿过端口则直通。", "왼쪽은 입력, 오른쪽은 출력입니다. 위에서부터 전력, 기체, 액체, 고체입니다. 배관을 포트에서 끝내면 전송하고, 이어 놓으면 통과합니다.", "Входы слева, выходы справа. Сверху вниз идут энергия, газ, жидкость и грузы. Для передачи завершите линию на порте. Сквозные линии проходят мимо.", "左が入力、右が出力。上から電力、気体、液体、固体です。配管はポートで止めると転送し、伸ばすと通過します。");
        public static string Panel => Pick("Multiplayer", "联机", "멀티플레이", "Сетевая игра", "通信");
        public static string Gas => Pick("Gas", "气体", "기체", "Газ", "気体");
        public static string Liquid => Pick("Liquid", "液体", "액체", "Жидкость", "液体");
        public static string Solid => Pick("Solids", "固体", "고체", "Грузы", "固体");
        public static string Power => Pick("Power", "电力", "전력", "Энергия", "電力");
        public static string Unwired => Pick("No wire", "未接线", "전선 없음", "Нет провода", "未配線");
        public static string Through => Pick("Bypass", "直通", "통과", "Транзит", "通過");
        public static string NoLine => Pick("No line", "未接管", "배관 없음", "Нет линии", "未接続");
        public static string Ready => Pick("Ready", "畅通", "준비됨", "Готово", "受入可");
        public static string Blocked => Pick("Blocked", "堵塞", "막힘", "Затор", "詰まり");
        public static string Standby => Pick("Idle", "待机", "대기", "Простой", "待機中");
        public static string NoDemand => Pick("Not ready", "对方未就绪", "상대 미준비", "Нет спроса", "相手待ち");
        public static string WaitPower => Pick("No supply", "等待供电", "전력 대기", "Нет энергии", "電力待ち");
        public static string SaveFailed => Pick("Cannot save cargo", "货物保存失败", "화물 저장 실패", "Ошибка записи груза", "貨物の保存失敗");
        public static string TooLarge => Pick("Cargo too large", "货物数据过大", "화물 데이터 초과", "Слишком большой груз", "貨物データが過大です");
        public static string InvalidCargo => Pick("Incompatible cargo", "货物不兼容", "호환되지 않는 화물", "Несовместимый груз", "非対応の貨物");
        public static string Delivered => Pick("Delivered", "已送达", "전송 완료", "Доставлено", "送信済み");
        public static string PeerBlocked => Pick("Blocked", "对方堵塞", "상대 막힘", "Затор", "相手側詰まり");
        public static string OutletBlocked => Pick("Outlet blocked", "出口堵塞", "출력 막힘", "Выход забит", "出口詰まり");
        public static string Received => Pick("Received", "已接收", "수신 완료", "Получено", "受信済み");
        public static string Receiving => Pick("Receiving", "接收中", "수신 중", "Приём", "受信中");
        public static string WaitInput => Pick("No input", "等待输入", "입력 대기", "Нет подачи", "入力待ち");
        public static string Checking => Pick("Checking", "查询中", "확인 중", "Проверка", "確認中");
        public static string Changed => Pick("Changed", "输入变化", "입력 변경", "Изменено", "入力変更");
        public static string InTransit => Pick("In transit", "待签收", "전송 중", "В пути", "転送中");
        public static string Copy => Pick("Click to copy address", "点击复制地址", "클릭하여 주소 복사", "Скопировать адрес", "クリックでアドレスをコピー");
        public static string Lan => Pick("LAN", "局域网", "LAN", "Локальная сеть", "LAN");
        public static string Scan => Pick("Scan LAN", "搜索局域网", "LAN 검색", "Поиск в сети", "LAN 検索");
        public static string Friends => Pick("Steam friends", "Steam 好友", "Steam 친구", "Друзья Steam", "Steam フレンド");
        public static string All => Pick("All friends", "全部好友", "모든 친구", "Все друзья", "全フレンド");
        public static string InGame => Pick("In game", "游戏中", "게임 중", "В игре", "プレイ中");
        public static string Back => Pick("Back to friends", "返回好友列表", "친구 목록으로", "К списку друзей", "フレンド一覧に戻る");
        public static string OnlyGame => Pick("Playing ONI only", "仅显示游戏中", "게임 중인 친구만", "Только в игре", "プレイ中のみ");
        public static string ShowAll => Pick("Show all friends", "显示全部好友", "모든 친구 보기", "Показать всех", "全員を表示");
        public static string Address => Pick("IPv4 or IP:port", "IPv4 或 IP:端口", "IPv4 또는 IP:포트", "IPv4 или IP:порт", "IPv4 または IP:ポート");
        public static string Find => Pick("Find", "查找", "찾기", "Найти", "検索");
        public static string InvalidIp => Pick("Invalid IPv4 or port", "地址或端口无效", "주소 또는 포트 오류", "Неверный адрес или порт", "アドレスかポートが無効です");
        public static string Connect => Pick("Link", "连接", "연결", "Связать", "接続");
        public static string Prev => Pick("Prev", "上一页", "이전", "Назад", "前へ");
        public static string Next => Pick("Next", "下一页", "다음", "Далее", "次へ");
        public static string Accept => Pick("Accept", "接受", "수락", "Принять", "承認");
        public static string Stop => Pick("Disconnect", "断开", "연결 해제", "Отключить", "切断");
        public static string Reject => Pick("Decline", "拒绝", "거절", "Отклонить", "拒否");
        public static string Cancel => Pick("Cancel", "取消", "취소", "Отменить", "取消");
        public static string Request => Pick("Link request", "连接申请", "연결 요청", "Запрос связи", "接続申請");
        public static string RequestTip => Pick("Click to review. Only accept trusted players.", "点击查看申请，仅接受可信玩家。", "클릭하여 확인하세요. 신뢰하는 플레이어만 수락하세요.", "Нажмите для проверки. Принимайте запросы только от знакомых.", "クリックで確認。信頼できる相手のみ承認してください。");
        public static string Trust => Pick("Verify the sender. Only accept trusted players. Rail cargo includes their save data.", "请核对来源，仅接受可信玩家。轨道货物含对方的存档数据。", "발신자를 확인하고 신뢰하는 플레이어만 수락하세요. 화물에는 상대의 저장 데이터가 포함됩니다.", "Проверьте отправителя. Доверяйте только знакомым игрокам. В грузах есть данные их сохранений.", "相手を確認し、信頼できるプレイヤーのみ承認してください。貨物には相手のセーブデータが含まれます。");
        public static string Wait => Pick("Waiting for approval at the other link.", "等待对方在连接器上接受申请。", "상대의 연결 승인을 기다립니다.", "Ждём подтверждения на другом конце.", "相手の承認を待っています。");
        public static string Remaining => Pick("{0} s left", "剩余 {0} 秒", "{0}초 남음", "Осталось {0} с", "残り {0} 秒");
        public static string Channels => Pick("Type    Send / Local output", "类型　发送 / 本地出口", "종류    전송 / 로컬 출력", "Тип    Отправка / Выход", "種類　送信 / 出力");
        public static string Resume => Pick("Reconnect to finish transfer", "有待签收传输，请重连原设备", "전송을 마치려면 다시 연결하세요", "Подключитесь для доставки", "転送を完了するには再接続");
        public static string LanHelp => Pick("Left in, right out. Power, gas, liquid, solids.\nEnter an IP to search directly.", "左进右出，依次为电、气、液、固。\n输入对方地址可直接查找。", "왼쪽 입력, 오른쪽 출력. 전력, 기체, 액체, 고체 순.\nIP 주소로 직접 검색할 수 있습니다.", "Слева вход, справа выход.\nДля прямого поиска введите IP.", "左が入力、右が出力。上から電気、気体、液体、固体。\nIP アドレスでも検索できます。");
        public static string SteamHelp => Pick("Use the same mod version.\nFind a friend's available links.", "双方需使用同版模组。\n点“查找”搜索好友的连接器。", "같은 버전의 모드가 필요합니다.\n친구의 연결기를 검색하세요.", "Нужна та же версия мода.\nНайдите свободный узел друга.", "同じバージョンの MOD が必要です。\nフレンドの接続先を検索します。");
        public static string SearchHint => Pick("Find links", "查找连接器", "연결기 찾기", "Поиск узла", "接続先を検索");
        public static string Offline => Pick("Steam unavailable", "Steam 不可用", "Steam 사용 불가", "Steam недоступен", "Steam 利用不可");
        public static string ResumeLan => Pick("Reconnect via LAN", "请用局域网重连", "LAN으로 다시 연결", "Повторите через LAN", "LAN で再接続");
        public static string ResumeSteam => Pick("Reconnect to friend", "请重连原好友", "친구에게 다시 연결", "Снова выберите друга", "同じフレンドに再接続");
        public static string Searching => Pick("Searching…", "搜索中…", "검색 중…", "Поиск…", "検索中…");
        public static string Sent => Pick("Request sent", "已发送申请", "요청 전송됨", "Запрос отправлен", "申請済み");
        public static string Disconnected => Pick("Disconnected", "已断开", "연결 끊김", "Отключено", "切断済み");
        public static string Connected => Pick("Connected", "已连接", "연결됨", "Связь установлена", "接続済み");
        public static string Device => Pick("Device", "设备", "장치", "Устройство", "端末");
        public static string PeerLeft => Pick("Peer disconnected", "对方已断开", "상대 연결 끊김", "Партнёр отключился", "相手が切断しました");
        public static string Found => Pick("Available links", "可用连接器", "사용 가능한 연결기", "Свободные узлы", "接続可能");
        public static string Incoming => Pick("Incoming request", "收到连接申请", "연결 요청 도착", "Входящий запрос", "接続申請が届きました");
        public static string Cancelled => Pick("Cancelled or declined", "已取消或拒绝", "취소 또는 거절됨", "Отменено или отклонено", "取消または拒否");
        public static string Timeout => Pick("Connection timed out", "连接超时", "연결 시간 초과", "Время связи истекло", "接続タイムアウト");
        public static string Expired => Pick("Request expired", "申请已过期", "요청 만료", "Запрос истёк", "申請期限切れ");
        public static string NotFound => Pick("No compatible links", "未找到同版空闲连接器", "연결 가능한 기기 없음", "Нет совместимых узлов", "接続先がありません");
        public static string ListenError => Pick("Cannot bind", "无法监听", "포트 사용 불가", "Порт недоступен", "待受失敗");
        public static string SteamInit => Pick("Starting Steam", "Steam 初始化中", "Steam 시작 중", "Запуск Steam", "Steam 初期化中");
        public static string SteamIdle => Pick("Steam disconnected", "Steam 未连接", "Steam 연결 끊김", "Steam отключён", "Steam 未接続");
        public static string SteamConnecting => Pick("Connecting to Steam", "Steam 连接中", "Steam 연결 중", "Подключение к Steam", "Steam 接続中");
        public static string Relay => Pick("Steam SDR relay", "Steam SDR 中继", "Steam SDR 중계", "Ретранслятор Steam SDR", "Steam SDR 中継");
        public static string NoFriends => Pick("Friends unavailable", "好友列表不可用", "친구 목록 사용 불가", "Список друзей недоступен", "一覧を取得できません");
        public static string SignIn => Pick("Sign in to Steam", "请登录 Steam", "Steam에 로그인하세요", "Войдите в Steam", "Steam にログイン");
        public static string SteamError => Pick("Steam P2P failed", "Steam P2P 监听失败", "Steam P2P 실패", "Ошибка Steam P2P", "Steam P2P エラー");
        public static string SdrReady => Pick("Steam online  SDR ready", "Steam 在线  SDR 就绪", "Steam 온라인  SDR 준비됨", "Steam в сети  SDR готов", "Steam オンライン  SDR 準備完了");
        public static string SdrDown => Pick("Steam online  No SDR", "Steam 在线  SDR 不可用", "Steam 온라인  SDR 불가", "Steam в сети  Нет SDR", "Steam オンライン  SDR 不可");
        public static string SdrInit => Pick("Steam online  Starting SDR", "Steam 在线  SDR 初始化中", "Steam 온라인  SDR 시작 중", "Steam в сети  Запуск SDR", "Steam オンライン  SDR 初期化中");
        public static string UseLan => Pick("Steam unavailable. Try LAN.", "Steam 不可用，请用局域网", "Steam 사용 불가. LAN을 이용하세요.", "Steam недоступен. Попробуйте LAN.", "Steam 利用不可。LAN をお試しください。");
    }
}
