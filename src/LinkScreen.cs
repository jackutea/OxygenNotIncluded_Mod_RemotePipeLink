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
        Device passengerPartner;
        MinionIdentity selected;
        bool confirming;
        GameObject departures, prevDupe, nextDupe, sendDupe;
        TextMeshProUGUI passenger, arrival, sendCaption;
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
        readonly string[] media = { L.Gas, L.Liquid, L.Solid, L.Power };
        static readonly int[] displayOrder = { Lanes.Power, 0, 1, 2 };

        public override bool IsValidForTarget(GameObject go) => go && go.GetComponent<Connector>();
        public override string GetTitle() => L.Panel;
        public override int GetSideScreenSortOrder() => 50;
        public override void ClearTarget() { target = null; passengerPartner = null; }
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
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = size;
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
            local.gameObject.AddComponent<ToolTip>().SetSimpleTooltip(L.Copy);
            status = Text(transform, "State", 29, 28, 15);
            status.color = rose;
            detail = Text(transform, "Peer", 56, 48, 13);
            browse = Box(transform, "Discover", 0, 0, 0, 348);
            Transform group = browse.transform;
            lanTab = ButtonAt(group, L.Scan, 10, 106, 3, () => { page = 0; target.Link.Search(Connector.Now); Refresh(); });
            steamTab = ButtonAt(group, L.Friends, 3, 106, 10, () => { page = 0; target.Link.Friends(); Refresh(); });
            ((RectTransform)lanTab.transform).anchorMax = new Vector2(.5f, 1);
            ((RectTransform)steamTab.transform).anchorMin = new Vector2(.5f, 1);
            lanTools = Box(group, "LanTools", 0, 140, 0, 28);
            steamTools = Box(group, "SteamTools", 0, 140, 0, 28);
            filter = ButtonAt(steamTools.transform, L.All, 10, 0, 10, () =>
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
            placeholder.text = L.Address;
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
            Pin(ButtonAt(lanTools.transform, L.Find, 0, 0, 0, () =>
            {
                var ep = Lan.Parse(ip.text);
                if (ep == null) { target.Link.Notice = L.InvalidIp; return; }
                page = 0;
                target.Link.Search(Connector.Now, ep);
            }), 60, true);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var row = Box(group, "Device", 0, 174 + i * 42, 0, 40);
                rows[i] = Text(row.transform, "DeviceName", 0, 40, 12, 10, 72);
                var action = ButtonAt(row.transform, L.Connect, 0, 6, 0, () =>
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
            previous = ButtonAt(group, L.Prev, 0, 306, 0, () => { if (page > 0) page--; });
            next = ButtonAt(group, L.Next, 0, 306, 0, () => page++);
            Pin(previous, 65, false);
            Pin(next, 65, true);
            pages = Text(group, "Page", 306, 28, 13, 77, 77);
            pages.alignment = TextAlignmentOptions.Center;
            accept = ButtonAt(transform, L.Accept, 10, 251, 10, () =>
            {
                // A different invitation may have arrived since the panel last refreshed.
                if (displayedRequest != null && target.Link.Incoming == displayedRequest)
                    target.Link.Accept(Connector.Now);
                Refresh();
            }, true);
            stop = ButtonAt(transform, L.Stop, 10, 292, 10, () => { target.Link.Disconnect(); Refresh(); });
            info = Text(transform, "Channels", 107, 140, 14);
            info.textWrappingMode = TextWrappingModes.Normal;
            departures = Box(transform, "Departures", 0, 107, 0, 174);
            var panel = departures.transform;
            arrival = Text(panel, "Arrival", 0, 24, 13);
            passenger = Text(panel, "Passenger", 28, 36, 16);
            passenger.alignment = TextAlignmentOptions.Center;
            prevDupe = ButtonAt(panel, L.PrevDupe, 10, 71, 3, () => Choose(-1));
            nextDupe = ButtonAt(panel, L.NextDupe, 3, 71, 10, () => Choose(1));
            ((RectTransform)prevDupe.transform).anchorMax = new Vector2(.5f, 1);
            ((RectTransform)nextDupe.transform).anchorMin = new Vector2(.5f, 1);
            sendDupe = ButtonAt(panel, L.SendDupe, 10, 115, 10, SendPassenger, true);
            sendCaption = sendDupe.GetComponentInChildren<TextMeshProUGUI>();
        }

        void Choose(int step)
        {
            var list = Components.LiveMinionIdentities.Items;
            int i = list.IndexOf(selected);
            selected = null;
            confirming = false;
            for (int n = 0; n < list.Count; n++)
            {
                i = (i + step + list.Count) % list.Count;
                if (target.Passengers.Eligible(list[i])) { selected = list[i]; break; }
            }
            RefreshPassengers();
        }

        void SendPassenger()
        {
            var port = target.Passengers;
            if (port == null || passengerPartner == null || passengerPartner != target.Link.Partner) return;
            if (port.Passenger) port.Cancel();
            else if (confirming)
            {
                confirming = false;
                port.Send(selected, passengerPartner);
            }
            else confirming = true;
            Refresh();
        }

        void RefreshPassengers()
        {
            var port = target.Passengers;
            var link = target.Link;
            var channel = link.Pipes[0];
            bool busy = link.Book.Busy;
            bool choosing = !busy && !port.Passenger;
            arrival.text = port.LastArrival == null ? channel.Receiving : L.Received + "   " + port.LastArrival;
            passenger.text = busy ? channel.Sending : port.Passenger ?
                port.Passenger.GetProperName() + "   " + (port.AtGate ? channel.Sending : L.Walking) :
                selected ? selected.GetProperName() : L.NoDupe;
            prevDupe.SetActive(choosing);
            nextDupe.SetActive(choosing);
            sendDupe.SetActive(!busy && (port.Passenger || selected));
            sendCaption.text = port.Passenger ? L.Cancel : confirming ? L.ConfirmDupe : L.SendDupe;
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
            local.text = "#" + link.Short + "   " + (steam ? link.SteamStatus : link.Address);
            status.text = link.Error ?? (link.Partner != null ? target.Ports?.Problem ?? target.Passengers?.Problem : null) ?? link.Notice;
            browse.SetActive(other == null);
            displayedRequest = link.Incoming;
            accept.SetActive(displayedRequest != null);
            stop.SetActive(other != null);
            bool gate = target.Passengers != null;
            bool showPassengers = gate && link.Partner != null;
            info.gameObject.SetActive(other != null && !showPassengers);
            departures.SetActive(showPassengers);
            if (!showPassengers) passengerPartner = null;
            if (other != null)
            {
                detail.text = (steam ? "Steam" : L.Lan) + " #" + other.Short + "  " + other.Label + "\n" +
                    (steam && link.Partner == null ? "Steam ID  " + other.Account : link.Route(other));
                stop.GetComponentInChildren<TextMeshProUGUI>().text = link.Incoming != null ? L.Reject : link.Partner != null ? L.Stop : L.Cancel;
                if (showPassengers)
                {
                    if (passengerPartner != link.Partner || !target.Passengers.Eligible(selected))
                    {
                        passengerPartner = link.Partner;
                        selected = null;
                        Choose(1);
                    }
                    else RefreshPassengers();
                    return;
                }
                info.text = gate ? L.GateHelp : link.Incoming != null ? L.Trust : L.Wait;
                if (link.Partner == null)
                    info.text += "\n\n" + string.Format(L.Remaining, Math.Max(0, (int)Math.Ceiling(other.Until - Connector.Now)));
                if (link.Pipes != null)
                {
                    info.text = L.Channels + "\n";
                    foreach (int i in displayOrder)
                        info.text += "\n" + media[i] + "    " + target.Ports.InputState(i, link.Pipes[i].Sending) + " / " + target.Ports.OutputState(i);
                }
                return;
            }
            lanTools.SetActive(!steam);
            steamTools.SetActive(steam);
            Color inactive = new Color32(86, 94, 120, 255);
            lanTab.GetComponent<Image>().color = steam ? inactive : rose;
            steamTab.GetComponent<Image>().color = steam ? rose : inactive;
            var friend = link.SelectedFriend;
            filter.GetComponentInChildren<TextMeshProUGUI>().text = friend != null ? L.Back :
                link.AllFriends ? L.OnlyGame : L.ShowAll;
            if (link.Book.Busy)
                detail.text = L.Resume + "\n" + (link.Book.OwnerAccount == 0 ? L.Lan : "Steam") +
                    " #" + link.Book.Owner.ToString("N").Substring(0, 6);
            else if (gate && friend == null) detail.text = L.Teleporter;
            else if (!steam) detail.text = L.LanHelp;
            else if (friend != null) detail.text = friend.Label + "\n" + link.Route(friend);
            else detail.text = L.SteamHelp;
            int count = Math.Max(1, (link.Found.Count + 2) / 3);
            page = Math.Min(count - 1, page);
            for (int i = 0; i < 3; i++)
            {
                int k = page * 3 + i;
                Device d = shown[i] = k < link.Found.Count ? link.Found[k] : null;
                rows[i].transform.parent.gameObject.SetActive(d != null);
                if (d == null) continue;
                bool isFriend = d.Id == Guid.Empty;
                actions[i].text = isFriend ? L.Find : L.Connect;
                rows[i].text = isFriend ? d.Label + "\n" + d.Account :
                    "#" + d.Short + "  " + d.Label + "\n" + link.Route(d);
            }
            previous.SetActive(page > 0);
            next.SetActive(page < count - 1);
            pages.text = count > 1 ? (page + 1) + " / " + count : "";
        }
    }
}
