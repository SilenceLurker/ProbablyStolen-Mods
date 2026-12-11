using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyModSupport;
using ProbablyRegistry;
using UnityEngine;

namespace ProbablyMCP
{
    public sealed class McpMod : IMod
    {
        private GameObject host;
        public void Init(ModManifest manifest) { }
        public void OnEnable()
        {
            if (host != null) return;
            host = new GameObject("Probably MCP");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Bridge>();
        }
        public void OnDisable()
        {
            if (host != null)
            {
                host.SetActive(false);
                UnityEngine.Object.Destroy(host);
                host = null;
            }
        }
    }

    public sealed class Bridge : MonoBehaviour
    {
        private const string ModId = "probably.mcp";
        private const string PhonePrefix = "probably.registry.contact:";
        private string session;
        private readonly Containers containers = new Containers();
        private readonly Gameplay gameplay = new Gameplay();
        private bool loaded;
        private float nextPoll;
        private float nextHeartbeat;
        private float nextErrorLog;

        private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private bool Ready => loaded && PlayerStore.HasInstance && EmporiumEntry.Instance != null;

        private void OnEnable()
        {
            session = Guid.NewGuid().ToString("N");
            ModHook.OnGameLoadedInit += Loading;
            ModHook.OnGameLoadedLate += Loaded;
            ModHook.OnNewGameStarted += NewGame;
        }
        private void OnDisable()
        {
            ModHook.OnGameLoadedInit -= Loading;
            ModHook.OnGameLoadedLate -= Loaded;
            ModHook.OnNewGameStarted -= NewGame;
            loaded = false;
            gameplay.Reset();
            try { ModHelper.DeleteModDataFile(ModId, "bridge.json"); }
            catch (Exception error) { Debug.LogWarning("Probably MCP shutdown: " + error.Message); }
        }
        private void Loading() { loaded = false; session = Guid.NewGuid().ToString("N"); containers.Reset(); gameplay.Reset(); }
        private void Loaded() { loaded = true; session = Guid.NewGuid().ToString("N"); containers.Reset(); gameplay.Reset(); }
        private void NewGame(string scenario) => Loaded();

        private void Update()
        {
            if (Time.realtimeSinceStartup < nextPoll) return;
            nextPoll = Time.realtimeSinceStartup + 0.2f;
            try
            {
                if (Time.realtimeSinceStartup >= nextHeartbeat)
                {
                    Write("bridge.json", new { session, ready = Ready, updatedAt = Now, version = "0.4.4" });
                    nextHeartbeat = Time.realtimeSinceStartup + 1;
                }
                foreach (string file in ModHelper.ListModDataFiles(ModId).Where(name => name.StartsWith("request-") && name.EndsWith(".json")).Take(4))
                    Handle(file);
            }
            catch (Exception error)
            {
                if (Time.realtimeSinceStartup >= nextErrorLog)
                {
                    Debug.LogWarning("Probably MCP bridge: " + error.Message);
                    nextErrorLog = Time.realtimeSinceStartup + 10;
                }
            }
        }

        private void Handle(string file)
        {
            string id = file.Substring(8, file.Length - 13);
            if (!Guid.TryParseExact(id, "N", out _)) return;
            string response = "response-" + id + ".json";
            string receipt = "receipt-" + id + ".json";
            if (ModHelper.ModDataFileExists(ModId, response))
            {
                ModHelper.DeleteModDataFile(ModId, file);
                return;
            }
            object result;
            try
            {
                string text = ModHelper.ReadModDataFileText(ModId, file);
                if (text == null || text.Length > 16384) throw new InvalidOperationException("Invalid request size.");
                var request = JObject.Parse(text);
                if ((string)request["session"] != session || (long?)request["expiresAt"] < Now || request["expiresAt"] == null)
                    throw new InvalidOperationException("Session changed or request expired. Read current state before acting again.");
                if (ModHelper.ModDataFileExists(ModId, receipt))
                    throw new InvalidOperationException("Request was already started. Inspect game state before deciding on another action.");
                // Persist before invoking game code. A crash cannot replay the same operation.
                Write(receipt, new { session, startedAt = Now });
                var args = request["arguments"] as JObject ?? new JObject();
                if ((string)request["tool"] == "batch_actions")
                {
                    string expectedSession = session;
                    long expiresAt = (long)request["expiresAt"];
                    JObject batch = Batch.Run(args, Execute, () => Ready && session == expectedSession && Now <= expiresAt);
                    result = new { ok = (bool)batch["complete"], data = batch };
                }
                else result = new { ok = true, data = Execute((string)request["tool"], args) };
            }
            catch (Exception error) { result = new { ok = false, error = error.Message }; }
            Write(response, result);
            ModHelper.DeleteModDataFile(ModId, file);
        }

        private object Execute(string tool, JObject args)
        {
            if (tool == "game_state")
            {
                if (!Ready) return new { session, ready = false };
                return Gameplay.ShopState(session);
            }
            if (!Ready) throw new InvalidOperationException("Load a shop before using this tool.");
            switch (tool)
            {
                case "gameplay_state":
                    return gameplay.Read();
                case "gameplay_action":
                    return gameplay.Act(args);
                case "inventory":
                    return containers.Inventory();
                case "containers":
                    return containers.List();
                case "inspect_item":
                case "move_item":
                case "use_item":
                case "pour_liquid":
                case "item_action":
                case "machine_button":
                case "finisher_recipes":
                case "select_finisher_recipe":
                    return containers.Execute(tool, args);
                case "contacts":
                    return PlayerStore.Instance.PhoneClientDict.Where(entry => entry.Value != null && entry.Value.ShownInPhoneBook()).Select(entry => new
                    {
                        number = entry.Key.ToString(), name = entry.Value.GetLocalizedDisplayName(),
                        npcId = NpcId(entry.Value), cooldown = entry.Value.currentCooldown,
                        canOrder = NpcId(entry.Value) != null
                    }).ToArray();
                case "supplier_offers":
                    return NpcRegistry.GetOffers(RequireContact(args, false));
                case "schedule_supplier":
                    string npc = RequireContact(args, true);
                    string tier = (string)args["tierId"];
                    if (string.IsNullOrEmpty(tier) || !NpcRegistry.GetOffers(npc).Any(offer => offer.TierId == tier))
                        throw new InvalidOperationException("Select an available tierId from supplier_offers.");
                    if (!NpcRegistry.TryScheduleNpc(npc, tier)) throw new InvalidOperationException("Appointment could not be scheduled. Check existing appointment and shop state.");
                    return new { scheduled = true, npcId = npc, tierId = tier, dueDay = StoreStation.GetDayCounter() + 1 };
                case "shop_shutter":
                    string action = (string)args["action"];
                    var store = PlayerStore.Instance;
                    if (action != "open" && action != "close") throw new InvalidOperationException("action must be open or close.");
                    var expected = action == "open" ? PlayerStore.StoreState.MORNING : PlayerStore.StoreState.OPEN;
                    if (store.storeState != expected || store.lockShutterButtonFlag > 0 || store.isClientBeingArrested || store.isHandlingShootout ||
                        StoreShutterButton.Instance == null || (action == "close" && !store.CanEndDay()))
                        throw new InvalidOperationException("Shutter action is unavailable in the current game state.");
                    StoreShutterButton.Instance.OnClick();
                    return new { requested = action, phase = store.storeState.ToString(), note = "Native shutter button invoked. Animation or in-game confirmation may still be pending. Read game_state to verify." };
                default: throw new InvalidOperationException("Unknown tool.");
            }
        }

        private static string NpcId(StorePhoneClient phone) => phone.dialogFuncId?.StartsWith(PhonePrefix) == true
            ? phone.dialogFuncId.Substring(PhonePrefix.Length) : null;

        private static string RequireContact(JObject args, bool ordering)
        {
            string npc = (string)args["npcId"];
            var phone = PlayerStore.Instance.PhoneClientDict.Values.FirstOrDefault(entry => NpcId(entry) == npc && npc != null);
            if (phone == null) throw new InvalidOperationException("NPC is not an unlocked registry phone contact.");
            if (ordering && (phone.currentCooldown > 0 || phone.phoneState == StorePhoneClient.PhoneState.Cooldown))
                throw new InvalidOperationException("Contact is on cooldown.");
            return npc;
        }
        private static void Write(string file, object value) => ModHelper.WriteModDataFileText(ModId, file, SafeJson.Write(value));
    }
}
