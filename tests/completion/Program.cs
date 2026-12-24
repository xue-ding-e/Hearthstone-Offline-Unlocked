using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Model;

// Runs the Heist, Tombs and shared adventure card scenarios.
//   CompletionTests                 run everything
//   CompletionTests --only DALA_    only scenarios that name a card ID starting with this text
//   CompletionTests --receipts FILE also write "cardId<TAB>scenario" for every proven card
internal static class Program
{
    private static int Main(string[] args)
    {
        var registered = RegisteredAdventureIds();
        string only = null, receipts = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--only" && i + 1 < args.Length) only = args[++i];
            else if (args[i] == "--receipts" && i + 1 < args.Length) receipts = args[++i];
            else { Console.Error.WriteLine("unknown argument " + args[i]); return 2; }
        }

        var scenarios = typeof(Program).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Select(method => new { Method = method, Ids = method.GetCustomAttributes<CardTestAttribute>().SelectMany(a => a.Ids).ToArray() })
            .Where(entry => entry.Ids.Length > 0 && (only == null || entry.Ids.Any(id => id.StartsWith(only, StringComparison.Ordinal))))
            .OrderBy(entry => entry.Method.DeclaringType.Name + "." + entry.Method.Name, StringComparer.Ordinal).ToArray();

        var failures = new List<string>();
        var proven = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var scenario in scenarios)
        {
            string name = scenario.Method.DeclaringType.Name + "." + scenario.Method.Name;
            try
            {
                if (scenario.Method.GetParameters().Length != 0) throw new Exception("a scenario takes no parameters");
                foreach (string id in scenario.Ids)
                    if (Cards.FromId(id) == null || !Cards.FromId(id).Implemented) throw new Exception("card is not implemented: " + id);
                scenario.Method.Invoke(null, null);
                foreach (string id in scenario.Ids) if (!proven.ContainsKey(id)) proven[id] = name;
                Console.WriteLine("PASS " + name + " [" + string.Join(",", scenario.Ids) + "]");
            }
            catch (Exception error)
            {
                Exception cause = error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
                failures.Add(name + " [" + string.Join(",", scenario.Ids) + "]: " + cause.Message + (Environment.GetEnvironmentVariable("CARDTEST_TRACE") == "1" ? " " + cause.StackTrace : ""));
            }
        }

        if (only == null)
        {
            // Every new definition, including enchantments and tokens, has an effect scenario.
            var covered = scenarios.SelectMany(scenario => scenario.Ids).ToHashSet(StringComparer.Ordinal);
            foreach (string id in registered)
                if (!covered.Contains(id)) failures.Add("no scenario for adventure card " + id);
        }

        if (scenarios.Length == 0) failures.Add("no matching card scenarios");
        foreach (string failure in failures) Console.Error.WriteLine("FAIL " + failure);
        if (receipts != null && failures.Count == 0)
            File.WriteAllLines(receipts, proven.Select(pair => pair.Key + "\t" + pair.Value));
        Console.WriteLine($"{(failures.Count == 0 ? "PASS" : "FAIL")} completion: scenarios={scenarios.Length} cards={proven.Count} " +
            $"registered={registered.Count} failures={failures.Count}");
        return failures.Count == 0 ? 0 : 1;
    }

    // Adventure-specific identities and returning boss cards and enchantments.
    private static SortedSet<string> RegisteredAdventureIds() => new SortedSet<string>(
        EffectModules.ByDbfId.Values.Where(id => id.StartsWith("DALA_", StringComparison.Ordinal) || id.StartsWith("ULDA_", StringComparison.Ordinal))
            .Concat(new[] { "BRMA01_3", "GBL_001e", "GBL_009e", "ICCA01_007", "ICCA01_008", "ICCA01_009", "ICCA01_010", "ICCA01_011" }),
        StringComparer.Ordinal);
}
