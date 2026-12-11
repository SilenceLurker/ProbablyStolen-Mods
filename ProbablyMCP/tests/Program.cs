using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProbablyMCP;
using ProbablyModSupport;

internal static class Program
{
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static JObject Step(string tool, object args) => new JObject { ["tool"] = tool, ["arguments"] = JObject.FromObject(args) };
    static JObject Plan(params JObject[] steps) => new JObject { ["steps"] = new JArray(steps) };
    static void TestObservationGate()
    {
        var gate = new ObservationGate();
        object firstCustomer = new object(), replacementCustomer = new object();
        string token = gate.Publish("offer:100", new[] { firstCustomer });
        gate.Consume(token, "offer:100", new[] { firstCustomer });
        bool rejected = false;
        try { gate.Consume(token, "offer:100", new[] { firstCustomer }); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Observation was replayable");
        foreach (var changed in new[] { (state: "offer:200", source: firstCustomer),
            (state: "offer:100", source: replacementCustomer) })
        {
            token = gate.Publish("offer:100", new[] { firstCustomer });
            rejected = false;
            try { gate.Consume(token, changed.state, new[] { changed.source }); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Changed offer or replaced customer accepted an old decision");
        }
        token = gate.Publish("confirm", new[] { firstCustomer });
        gate.Reset();
        rejected = false;
        try { gate.Consume(token, "confirm", new[] { firstCustomer }); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Reload retained an actionable observation");
        token = gate.Publish("confirm", new[] { firstCustomer });
        int effects = 0;
        try { gate.Consume(token, "confirm", new[] { firstCustomer }); effects++; throw new Exception("Native action failed after effect"); }
        catch (Exception) { }
        try { gate.Consume(token, "confirm", new[] { firstCustomer }); effects++; }
        catch (InvalidOperationException) { }
        Check(effects == 1, "Partial failure could replay an observation");
        Console.WriteLine("Gameplay observation identity, changed offer, reload and replay guards passed.");
    }
    static void Main()
    {
        TestServiceRows();
        TestMerchantPaging();
        TestJsonIsolation();
        TestObservationGate();
        var inspect = Step("inspect_item", new { itemRef = "bottle" });
        var pour = Step("pour_liquid", new { itemRef = "pipette", targetRef = "bottle" });
        int calls = 0;
        // Prevalidate the entire batch: malformed later steps must prevent all mutations.
        foreach (var bad in new[] {
            Plan(inspect, Step("batch_actions", new { steps = new object[0] })),
            Plan(inspect, Step("move_item", new { itemRef = "a", storageRef = "b", quantity = 0 })),
            Plan(inspect, Step("use_item", new { itemRef = "a" })), Plan(),
            Plan(Enumerable.Range(0, 33).Select(_ => (JObject)inspect.DeepClone()).ToArray())
        })
        {
            bool threw = false;
            try { Batch.Run(bad, (_, __) => { calls++; return new { }; }, () => true); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && calls == 0, "Malformed batch mutated state");
        }
        var sequence = Plan(pour, pour, inspect);
        var result = Batch.Run(sequence, (tool, _) => {
            calls++;
            if (calls == 2) throw new InvalidOperationException("target full");
            return new { sourceVolumeChangeUl = -5000 };
        }, () => true);
        Check(calls == 2 && !(bool)result["complete"] && (int)result["completedSteps"] == 1 &&
            (int)result["failedIndex"] == 1 && result["results"].Count() == 2, "Failure did not stop or retain progress");
        calls = 0;
        result = Batch.Run(sequence, (_, __) => { calls++; return new { sourceVolumeChangeUl = -1000 }; }, () => calls < 1);
        Check(calls == 1 && (int)result["failedIndex"] == 1, "Session/expiry guard failed");
        foreach (var entry in new[] {
            (step: pour, data: (object)new { sourceVolumeChangeUl = 0 }),
            (step: Step("move_item", new { itemRef = "a", storageRef = "b", quantity = 2 }), data: (object)new { moved = 1, requested = 2 }),
            (step: Step("machine_button", new { itemRef = "a", buttonRef = "b" }), data: (object)new { invoked = false })
        })
        {
            calls = 0;
            result = Batch.Run(Plan(entry.step, inspect), (_, __) => { calls++; return entry.data; }, () => true);
            Check(calls == 1 && !(bool)result["complete"], "Native incomplete operation did not stop");
        }
        var order = new System.Collections.Generic.List<string>();
        result = Batch.Run(Plan(Step("item_action", new { itemRef = "a", action = "activate" }), pour, inspect),
            (tool, _) => { order.Add(tool); return tool == "pour_liquid" ? (object)new { sourceVolumeChangeUl = -1000 } : new { invoked = "activate" }; }, () => true);
        Check((bool)result["complete"] && (int)result["completedSteps"] == 3 && result["failedIndex"].Type == JTokenType.Null &&
            string.Join(",", order) == "item_action,pour_liquid,inspect_item", "Successful sequence changed order");
        Console.WriteLine("Batch tests passed: validation, ordering, partial effects, native failures, session/expiry stop.");
    }

    static void TestServiceRows()
    {
        var services = new[] { (id: "clean", label: "清洁服务", cost: "3C", active: false),
            (id: "mandatory", label: "保护费", cost: "0C", active: true) };
        Check(ServiceRowMatch.Find(services.Reverse(), "清洁服务", "3C", false) == "clean", "Service mapping depended on row order");
        Check(ServiceRowMatch.Find(services, "清洁服务", "4C", false) == null, "Stale service cost accepted");
        Check(ServiceRowMatch.Find(services, "清洁服务", "3C", true) == null, "UI/model state mismatch accepted");
        Check(ServiceRowMatch.Find(services, null, "3C", false) == null, "Missing service label accepted");
        Check(ServiceRowMatch.Find(services.Concat(new[] { ("other", "清洁服务", "3C", false) }),
            "清洁服务", "3C", false) == null, "Ambiguous translated service accepted");
        var gate = new ObservationGate();
        var checkbox = new object();
        foreach (string changed in new[] { "clean:on;cost:3;cash:10", "clean:off;cost:4;cash:10", "clean:off;cost:3;cash:2" })
        {
            string token = gate.Publish("clean:off;cost:3;cash:10", new[] { checkbox });
            bool rejected = false;
            try { gate.Consume(token, changed, new[] { checkbox }); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Service selection/cost/funds change retained stale decision");
        }
        Console.WriteLine("Night service mapping and changed selection/cost/funds guards passed.");
    }

    static void TestMerchantPaging()
    {
        foreach (string label in new[] { "浏览货物 · 1/3", "Browse stock · 1/3", "空间不足 · 1/3" })
            Check(MerchantPageLabel.Parse(label) == (1, 3), "Localized pager ordinal was lost");
        foreach (string label in new[] { null, "", "1/3", "浏览货物 · 0/3", "浏览货物 · 4/3", "浏览货物 · 1/0",
            "浏览货物 · 1/3/4", "浏览货物 · 1/99999999999999999", "浏览货物 · x/3" })
            Check(MerchantPageLabel.Parse(label) == ((int?)null, (int?)null), "Unknown pager layout fabricated a page count");
        var gate = new ObservationGate();
        var customer = new object();
        var button = new object();
        string token = gate.Publish("page:1/2;goods:A;price:50", new[] { customer, button });
        bool rejected = false;
        try { gate.Consume(token, "page:2/2;goods:B;price:50", new[] { customer, button }); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Page change retained a purchase decision at the same price");
        token = gate.Publish("page:1/2", new[] { customer, button });
        rejected = false;
        try { gate.Consume(token, "page:1/2", new[] { customer, new object() }); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Rebuilt pager retained a stale button decision");
        Console.WriteLine("Merchant page labels and changed-page/rebuilt-control guards passed.");
    }

    public sealed class Data { public int Count { get; set; } }

    static void TestJsonIsolation()
    {
        var previous = JsonConvert.DefaultSettings;
        try
        {
            JsonConvert.DefaultSettings = () => throw new Exception("Global JSON settings must not run");
            Check(SafeJson.Read<Data>("{\"Count\":7}", strict: true).Count == 7, "Config read changed");
            Check(SafeJson.Write(new Data { Count = 7 }) == "{\"Count\":7}", "Serialized state changed");
            Check((int)SafeJson.Token(new Data { Count = 7 })["Count"] == 7, "Batch token inherited defaults");
            Check(SafeJson.Read<Data>("{\"$type\":\"NotARealType\",\"Count\":8}").Count == 8, "Type metadata was resolved");
            foreach (string invalid in new[] { "{\"Unknown\":1}", "{\"Count\":1} {\"Count\":2}" })
            {
                bool rejected = false;
                try { SafeJson.Read<Data>(invalid, strict: true); }
                catch (JsonException) { rejected = true; }
                Check(rejected, "Invalid config accepted");
            }
            bool depthRejected = false;
            try { SafeJson.Read<object>(new string('[', 25) + "0" + new string(']', 25)); }
            catch (JsonException) { depthRejected = true; }
            Check(depthRejected, "JSON depth limit lost");
        }
        finally { JsonConvert.DefaultSettings = previous; }
        Console.WriteLine("JSON tests passed: isolated defaults, ordinary roundtrip, inert type metadata, strict fields, trailing data and depth limit.");
    }
}
