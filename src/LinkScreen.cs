using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InterdimensionalLink
{
    [HarmonyPatch(typeof(DetailsScreen), "OnPrefabInit")]
    static class InstallScreen
    {
        static void Postfix(DetailsScreen __instance, List<DetailsScreen.SideScreenRef> ___sideScreens)
        {
            var root = new GameObject("InterdimensionalLinkPanel", typeof(RectTransform));
            root.SetActive(false);
            root.layer = __instance.gameObject.layer;
            root.transform.SetParent(__instance.transform, false);
            var screen = root.AddComponent<LinkScreen>();
            screen.ContentContainer = root;
            ___sideScreens.Add(new DetailsScreen.SideScreenRef
            {
                name = root.name,
                tab = DetailsScreen.SidescreenTabTypes.Config,
                screenPrefab = screen
            });
        }
    }

    public sealed class LinkScreen : SideScreenContent
    {
        Connector target;
        Device displayedRequest;
        TextMeshProUGUI local, status, detail, pages;
        readonly TextMeshProUGUI[] rows = new TextMeshProUGUI[3];
        readonly Device[] shown = new Device[3];
        GameObject browse, accept, stop, previous, next, lanTools, steamTools, lanTab, steamTab, filter;
        readonly TextMeshProUGUI[] actions = new TextMeshProUGUI[3];
        KInputTextField ip;
        int page;
        float refresh;
        static readonly Color ink = new Color32(53, 56, 73, 255);
        static readonly Color rose = new Color32(176, 68, 117, 255);
        static readonly string[] media = { "气体", "液体", "固体" };

        public override bool IsValidForTarget(GameObject go) => go && go.GetComponent<Connector>();
        public override string GetTitle() => "异维连接器 · 联机";
        public override int GetSideScreenSortOrder() => 50;
        public override void ClearTarget() { target = null; }
        public override void SetTarget(GameObject go)
        {
            if (!local) Build();
            var current = go.GetComponent<Connector>();
            if (target != current)
            {
                page = 0;
                target = current;
                var link = target.Link;
                if (link != null && link.Partner == null && link.Incoming == null && link.Dialing == null)
                {
                    if (link.OnSteam) link.Friends(link.AllFriends);
                    else link.Search(Connector.Now);
                }
            }
            Refresh();
        }

        static GameObject Box(Transform parent, string name, float left, float top, float right, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0, 1);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
            return go;
        }

        static TextMeshProUGUI Text(Transform parent, string name, float top, float height, float size = 14, float left = 10, float right = 10)
        {
            var label = Box(parent, name, left, top, right, height).AddComponent<TextMeshProUGUI>();
            if (Localization.FontAsset != null) label.font = Localization.FontAsset;
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = ink;
            label.richText = false;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.margin = Vector4.zero;
            return label;
        }

        static GameObject ButtonAt(Transform parent, string caption, float left, float y, float right, System.Action click, bool highlight = false)
        {
            GameObject obj = Box(parent, caption, left, y, right, 28);
            var bg = obj.AddComponent<Image>();
            bg.color = highlight ? rose : new Color32(86, 94, 120, 255);
            var button = obj.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => click());
            var text = Text(obj.transform, "Label", 0, 28, 14, 2, 2);
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.text = caption;
            return obj;
        }

        static void Pin(GameObject go, float width, bool right)
        {
            var rt = (RectTransform)go.transform;
            var p = rt.offsetMax;
            rt.anchorMin = rt.anchorMax = new Vector2(right ? 1 : 0, 1);
            rt.sizeDelta = new Vector2(width, 28);
            rt.anchoredPosition = new Vector2(right ? -width - 10 : 10, p.y);
        }

        void Build()
        {
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(260, 348);
            var layout = gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 348;
            layout.flexibleWidth = 1;
            gameObject.AddComponent<Image>().color = new Color32(231, 232, 238, 255);
            local = Text(transform, "Local", 4, 24, 13);
            local.raycastTarget = true;
            var copy = local.gameObject.AddComponent<Button>();
            copy.targetGraphic = local;
            copy.onClick.AddListener(() =>
            {
                if (target && target.Link != null && !target.Link.OnSteam) GUIUtility.systemCopyBuffer = target.Link.Address;
            });
            local.gameObject.AddComponent<ToolTip>().SetSimpleTooltip("点击复制本机地址和端口");
            status = Text(transform, "State", 29, 28, 15);
            status.color = rose;
            detail = Text(transform, "Peer", 56, 48, 13);
            browse = Box(transform, "Discover", 0, 0, 0, 348);
            Transform group = browse.transform;
            lanTab = ButtonAt(group, "搜索局域网", 10, 106, 3, () => { page = 0; target.Link.Search(Connector.Now); Refresh(); });
            steamTab = ButtonAt(group, "Steam 好友", 3, 106, 10, () => { page = 0; target.Link.Friends(); Refresh(); });
            ((RectTransform)lanTab.transform).anchorMax = new Vector2(.5f, 1);
            ((RectTransform)steamTab.transform).anchorMin = new Vector2(.5f, 1);
            lanTools = Box(group, "LanTools", 0, 140, 0, 28);
            steamTools = Box(group, "SteamTools", 0, 140, 0, 28);
            filter = ButtonAt(steamTools.transform, "全部好友", 10, 0, 10, () =>
            {
                page = 0;
                var link = target.Link;
                link.Friends(link.SelectedFriend != null ? link.AllFriends : !link.AllFriends);
                Refresh();
            });
            var field = Box(lanTools.transform, "IPv4", 10, 0, 75, 28);
            field.SetActive(false);
            var fieldImage = field.AddComponent<Image>();
            fieldImage.color = Color.white;
            var viewport = Box(field.transform, "Viewport", 5, 0, 5, 28);
            viewport.AddComponent<RectMask2D>();
            var text = Text(viewport.transform, "Input", 0, 28, 13, 0, 0);
            var placeholder = Text(viewport.transform, "Hint", 0, 28, 13, 0, 0);
            placeholder.text = "IPv4 或 IP:端口";
            placeholder.color = Color.gray;
            ip = field.AddComponent<KInputTextField>();
            ip.textViewport = (RectTransform)viewport.transform;
            ip.textComponent = text;
            ip.placeholder = placeholder;
            ip.targetGraphic = fieldImage;
            ip.characterLimit = 21;
            ip.lineType = TMP_InputField.LineType.SingleLine;
            var wrapper = field.AddComponent<KInputField>();
            wrapper.activateOnSpawn = true;
            AccessTools.Field(typeof(KInputField), "inputField").SetValue(wrapper, ip);
            field.SetActive(true);
            Pin(ButtonAt(lanTools.transform, "查找", 0, 0, 0, () =>
            {
                var ep = Lan.Parse(ip.text);
                if (ep == null) { target.Link.Notice = "请输入有效的 IPv4 地址和端口"; return; }
                page = 0;
                target.Link.Search(Connector.Now, ep);
            }), 60, true);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var row = Box(group, "Device", 0, 174 + i * 42, 0, 40);
                rows[i] = Text(row.transform, "DeviceName", 0, 40, 12, 10, 72);
                var action = ButtonAt(row.transform, "连接", 0, 6, 0, () =>
                {
                    var d = shown[k];
                    if (d == null || !target.Link.Found.Contains(d)) return;
                    if (d.Id == Guid.Empty) { page = 0; target.Link.FindFriend(d, Connector.Now); }
                    else target.Link.Connect(d, Connector.Now);
                    Refresh();
                }, true);
                Pin(action, 58, true);
                actions[i] = action.GetComponentInChildren<TextMeshProUGUI>();
            }
            previous = ButtonAt(group, "上一页", 0, 306, 0, () => { if (page > 0) page--; });
            next = ButtonAt(group, "下一页", 0, 306, 0, () => page++);
            Pin(previous, 65, false);
            Pin(next, 65, true);
            pages = Text(group, "Page", 306, 28, 13, 77, 77);
            pages.alignment = TextAlignmentOptions.Center;
            accept = ButtonAt(transform, "接受连接", 10, 251, 10, () =>
            {
                // A different invitation may have arrived since the panel last refreshed.
                if (displayedRequest != null && target.Link.Incoming == displayedRequest)
                    target.Link.Accept(Connector.Now);
                Refresh();
            }, true);
            stop = ButtonAt(transform, "断开", 10, 292, 10, () => { target.Link.Disconnect(); Refresh(); });
            info = Text(transform, "Channels", 107, 140, 14);
        }

        TextMeshProUGUI info;
        void Update()
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + .18f; Refresh(); }
        }

        void Refresh()
        {
            if (!target || target.Link == null || !local) return;
            Peer link = target.Link;
            Device other = link.Partner ?? link.Incoming ?? link.Dialing;
            bool steam = link.OnSteam;
            local.raycastTarget = !steam;
            local.text = (steam ? link.SteamStatus : "本机  " + link.Address) + "  ·  " + link.Id.ToString("N").Substring(0, 6);
            status.text = link.Error ?? (link.Partner != null ? target.Ports.Problem : null) ?? link.Notice;
            browse.SetActive(other == null);
            displayedRequest = link.Incoming;
            accept.SetActive(displayedRequest != null);
            stop.SetActive(other != null);
            info.gameObject.SetActive(other != null);
            if (other != null)
            {
                detail.text = (steam ? "Steam" : "局域网") + " · " + other.Short + " · " + other.Label + "\n" +
                    (steam && link.Partner == null ? "Steam ID  " + other.Account : link.Route(other));
                stop.GetComponentInChildren<TextMeshProUGUI>().text = link.Incoming != null ? "拒绝" : link.Partner != null ? "断开连接" : "取消申请";
                info.text = link.Incoming != null ? "请核对" + (steam ? "好友账号" : "对方地址") + "，仅接受可信玩家。\n接受后将双向传输物资。\n轨道物品包含对方的存档数据。" : "请对方在建筑面板中接受连接。";
                if (link.Partner == null)
                    info.text += "\n\n申请剩余 " + Math.Max(0, (int)Math.Ceiling(other.Until - Connector.Now)) + " 秒";
                if (link.Pipes != null)
                {
                    info.text = "管线       发送状态 / 本地出口\n";
                    for (int i = 0; i < 3; i++)
                        info.text += "\n" + media[i] + "       " + link.Pipes[i].Sending + " / " + target.Ports.OutputState(i);
                }
                return;
            }
            lanTools.SetActive(!steam);
            steamTools.SetActive(steam);
            Color inactive = new Color32(86, 94, 120, 255);
            lanTab.GetComponent<Image>().color = steam ? inactive : rose;
            steamTab.GetComponent<Image>().color = steam ? rose : inactive;
            var friend = link.SelectedFriend;
            filter.GetComponentInChildren<TextMeshProUGUI>().text = friend != null ? "返回好友列表" :
                link.AllFriends ? "仅显示正在玩《缺氧》的好友" : "显示全部好友";
            if (link.Book.Busy)
                detail.text = "有待签收货物，请重连原设备\n" + (link.Book.OwnerAccount == 0 ? "局域网" : "Steam 原好友") +
                    " · " + link.Book.Owner.ToString("N").Substring(0, 6);
            else if (!steam) detail.text = "左进右出，从上到下为气、液、固。\n跨路由可输入对方地址查找。";
            else if (friend != null) detail.text = friend.Label + "\n" + link.Route(friend);
            else detail.text = "好友需安装同版模组并建好连接器。\n点“查找”查看对方空闲的建筑。";
            int count = Math.Max(1, (link.Found.Count + 2) / 3);
            page = Math.Min(count - 1, page);
            for (int i = 0; i < 3; i++)
            {
                int k = page * 3 + i;
                Device d = shown[i] = k < link.Found.Count ? link.Found[k] : null;
                rows[i].transform.parent.gameObject.SetActive(d != null);
                if (d == null) continue;
                bool isFriend = d.Id == Guid.Empty;
                actions[i].text = isFriend ? "查找" : "连接";
                rows[i].text = isFriend ? d.Label + "\n" + d.Account :
                    d.Short + " · " + d.Label + "\n" + link.Route(d);
            }
            previous.SetActive(page > 0);
            next.SetActive(page < count - 1);
            pages.text = count > 1 ? (page + 1) + " / " + count : "";
        }
    }
}
