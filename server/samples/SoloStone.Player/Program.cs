using System.Net;
using SoloStone.Server.Protocol;

try
{
    if (args is ["--probe", var address])
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var session = await MatchClient.ConnectAsync(IPEndPoint.Parse(address),
            [PlayerFormats.Standard, PlayerFormats.Wild, PlayerFormats.Classic], timeout.Token, "solostone-player-probe");
        Console.WriteLine($"protocol={session.Hello.ProtocolVersion} formats={string.Join(",", session.Hello.RulesetIds)}");
        return 0;
    }
    if (args is ["--help"] or [])
    {
        Console.WriteLine("""
            SoloStone.Player --probe IP:PORT
            SoloStone.Player --practice IP:PORT RESULT_DIR [standard_casual|classic_casual]
            SoloStone.Player --seat A|B IP:PORT TEST_ID_N GAMES RESULT_DIR MODE
            SoloStone.Player --secure-seat A|B HOST TEST_ID_N GAMES RESULT_DIR MODE
            SoloStone.Player --arranged-seat A|B HOST TEST_ID_N 1 RESULT_DIR MODE
            Secure transports require HOU_TEST_ACCESS_FILE. Do not pass a credential on the command line.
            Use a dedicated test realm and a fresh output directory. TEST_ID_N is a shared 32-digit GUID.
            """);
        return 0;
    }
    await ExternalSeat.Run(args);
    return 0;
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    Console.Error.WriteLine(error is OperationCanceledException ? "Player timeout" : "Player: " + error.Message);
    return 1;
}
