using HarmonyLib;
using SoloStone.NativePlatform;
using SoloStone.Platform;
using SoloStone.Server.Rules;

if (args is ["--help"]) return await PlatformRuntime.RunAsync(args);

RulesetCatalog.UseLocalClassicCache();
HeadlessHooks.Install(new Harmony("solostone.private.native.projection"));
using var boards = new NativeBoardFactory();
Console.WriteLine("Optional local renderer. Share only this public verification key with the intended players:");
Console.WriteLine(Convert.ToBase64String(boards.PublicKey));
return await PlatformRuntime.RunAsync(args, boards);
