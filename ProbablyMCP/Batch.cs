using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyModSupport;

namespace ProbablyMCP
{
    // Pure sequencing logic; all game access remains in Containers on Unity's main thread.
    internal static class Batch
    {
        private static readonly Dictionary<string, string[]> Fields = new Dictionary<string, string[]>
        {
            ["inspect_item"] = new[] { "itemRef" },
            ["move_item"] = new[] { "itemRef", "storageRef", "quantity" },
            ["use_item"] = new[] { "itemRef", "targetRef" },
            ["pour_liquid"] = new[] { "itemRef", "targetRef" },
            ["item_action"] = new[] { "itemRef", "action" },
            ["machine_button"] = new[] { "itemRef", "buttonRef" },
            ["select_finisher_recipe"] = new[] { "itemRef", "recipeId" }
        };

        internal static JObject Run(JObject args, Func<string, JObject, object> execute, Func<bool> canContinue)
        {
            if (args.Properties().Any(p => p.Name != "steps") || !(args["steps"] is JArray steps) || steps.Count < 1 || steps.Count > 32)
                throw new InvalidOperationException("Batch requires 1 to 32 steps.");
            // Reject malformed later steps before any earlier operation can mutate the game.
            foreach (JToken token in steps) Validate(token);
            var results = new JArray();
            for (int index = 0; index < steps.Count; index++)
            {
                string tool = (string)steps[index]["tool"];
                try
                {
                    if (!canContinue()) throw new InvalidOperationException("Session changed, game unavailable, or request expired.");
                    var data = SafeJson.Token(execute(tool, (JObject)steps[index]["arguments"]));
                    bool accepted = tool != "machine_button" || (bool?)data["invoked"] == true;
                    if (tool == "move_item") accepted = (int?)data["moved"] == (int?)data["requested"];
                    if (tool == "pour_liquid") accepted = (int?)data["sourceVolumeChangeUl"] < 0;
                    results.Add(new JObject { ["index"] = index, ["tool"] = tool, ["ok"] = accepted, ["data"] = data });
                    if (!accepted) return Finish(false, index, steps.Count, results);
                }
                catch (Exception error)
                {
                    results.Add(new JObject { ["index"] = index, ["tool"] = tool, ["ok"] = false, ["error"] = error.Message });
                    return Finish(false, index, steps.Count, results);
                }
            }
            return Finish(true, steps.Count, steps.Count, results);
        }

        private static JObject Finish(bool complete, int completed, int total, JArray results) => new JObject
        {
            ["complete"] = complete, ["completedSteps"] = completed, ["totalSteps"] = total,
            ["failedIndex"] = complete ? JValue.CreateNull() : new JValue(completed), ["results"] = results,
            ["note"] = complete ? "Actions invoked in order. Inspect final state; processing/heating may still be pending."
                : "Stopped at failedIndex (zero-based). Earlier actions remain applied; the failed step may have partial effects. Inspect state before resuming. Never replay the whole batch blindly."
        };

        private static void Validate(JToken token)
        {
            if (!(token is JObject step) || step.Properties().Count() != 2 || step["tool"]?.Type != JTokenType.String ||
                !Fields.TryGetValue((string)step["tool"], out string[] fields) || !(step["arguments"] is JObject args) ||
                args.Properties().Count() != fields.Length || args.Properties().Any(p => !fields.Contains(p.Name)))
                throw new InvalidOperationException("Invalid or unsupported batch step.");
            foreach (string field in fields)
            {
                JToken value = args[field];
                if (field == "quantity")
                {
                    if (value?.Type != JTokenType.Integer || (long)value < 1 || (long)value > int.MaxValue)
                        throw new InvalidOperationException("Invalid batch quantity.");
                }
                else if (value?.Type != JTokenType.String || string.IsNullOrEmpty((string)value) || ((string)value).Length > 200)
                    throw new InvalidOperationException("Invalid batch argument " + field);
            }
            if ((string)step["tool"] == "item_action" && (string)args["action"] != "activate" && (string)args["action"] != "toggle")
                throw new InvalidOperationException("Invalid item action.");
        }
    }
}
