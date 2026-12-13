using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LineConsole.Infrastructure.Demo.FakeLine;

/// <summary>
/// 展示模式的「假 LINE 平台」狀態：每個 Channel Access Token 對應一個頻道，
/// 存它的圖文選單、圖片和預設選單。整個程式共用一份（singleton），重開程式就清空。
/// </summary>
public sealed class FakeLineStore
{
    private readonly ConcurrentDictionary<string, Channel> _channels = new();

    /// <summary>沒看過的 token 就開一個新頻道（展示模式註冊新帳號時，隨便填的 token 也能用）</summary>
    public Channel this[string accessToken] => _channels.GetOrAdd(accessToken, _ => new Channel());

    public sealed class Channel
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, JsonObject> _menus = new();
        private readonly Dictionary<string, (byte[] Bytes, string ContentType)> _images = new();
        private string? _defaultMenuId;

        public string AddMenu(JsonObject menu)
        {
            var id = "richmenu-" + Guid.NewGuid().ToString("N");
            menu["richMenuId"] = id;
            lock (_gate) _menus[id] = menu;
            return id;
        }

        public JsonObject? GetMenu(string id)
        {
            lock (_gate) return _menus.TryGetValue(id, out var m) ? (JsonObject)m.DeepClone() : null;
        }

        public List<JsonObject> ListMenus()
        {
            lock (_gate) return _menus.Values.Select(m => (JsonObject)m.DeepClone()).ToList();
        }

        public bool RemoveMenu(string id)
        {
            lock (_gate)
            {
                if (!_menus.Remove(id)) return false;
                _images.Remove(id);
                if (_defaultMenuId == id) _defaultMenuId = null;
                foreach (var user in _userMenus.Where(x => x.Value == id).Select(x => x.Key).ToList())
                    _userMenus.Remove(user);   // LINE 刪掉選單時，綁定這個選單的人自動回到預設選單
                return true;
            }
        }

        public bool SetImage(string id, byte[] bytes, string contentType)
        {
            lock (_gate)
            {
                if (!_menus.ContainsKey(id)) return false;
                _images[id] = (bytes, contentType);
                return true;
            }
        }

        public byte[]? GetImage(string id)
        {
            lock (_gate) return _images.TryGetValue(id, out var img) ? img.Bytes : null;
        }

        public bool SetDefault(string id)
        {
            lock (_gate)
            {
                if (!_menus.ContainsKey(id)) return false;
                _defaultMenuId = id;
                return true;
            }
        }

        public string? DefaultMenuId
        {
            get { lock (_gate) return _defaultMenuId; }
        }

        public void ClearDefault()
        {
            lock (_gate) _defaultMenuId = null;
        }

        // ---------- Webhook 設定 ----------
        private string? _webhookEndpoint;

        public string? WebhookEndpoint
        {
            get { lock (_gate) return _webhookEndpoint; }
            set { lock (_gate) _webhookEndpoint = value; }
        }

        // ---------- 好友名單（GET /v2/bot/followers/ids） ----------
        private readonly List<string> _followers = new();

        /// <summary>
        /// 認證、進階帳號才能用好友名單 API；未認證的帳號 LINE 回 403。展示模式預設是認證帳號。
        /// </summary>
        public bool IsVerified { get; set; } = true;

        public void AddFollowers(IEnumerable<string> userIds)
        {
            lock (_gate)
                foreach (var id in userIds)
                    if (!_followers.Contains(id)) _followers.Add(id);
        }

        public List<string> Followers
        {
            get { lock (_gate) return _followers.ToList(); }
        }

        // ---------- 個別好友綁定的選單（POST /v2/bot/richmenu/bulk/link、unlink） ----------
        private readonly Dictionary<string, string> _userMenus = new(StringComparer.Ordinal);

        /// <summary>呼叫了幾次批次綁定／解除（測試確認有分批）</summary>
        public int BulkCalls { get; private set; }

        public bool LinkUsers(string menuId, IEnumerable<string> userIds)
        {
            lock (_gate)
            {
                BulkCalls++;
                if (!_menus.ContainsKey(menuId)) return false;
                foreach (var u in userIds) _userMenus[u] = menuId;
                return true;
            }
        }

        public void UnlinkUsers(IEnumerable<string> userIds)
        {
            lock (_gate)
            {
                BulkCalls++;
                foreach (var u in userIds) _userMenus.Remove(u);
            }
        }

        /// <summary>這位好友綁定的選單；沒有就是看預設選單</summary>
        public string? UserMenu(string userId)
        {
            lock (_gate) return _userMenus.GetValueOrDefault(userId);
        }

        public Dictionary<string, string> UserMenus
        {
            get { lock (_gate) return new Dictionary<string, string>(_userMenus); }
        }
    }
}
