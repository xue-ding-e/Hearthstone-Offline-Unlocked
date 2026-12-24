using SoloStone.ClientSetup;

try
{
    using var stopped = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopped.Cancel(); };
    var prior = -10;
    void Progress(int percent)
    {
        if (percent - prior < 10 && percent != 100) return;
        prior = percent;
        Console.WriteLine($"Progress {percent}%");
    }
    if (args is [] or ["--help"])
    {
        Console.WriteLine("""
            SoloStone.ClientArchive capture ORIGINAL_FOLDER NAME.ssclient
            SoloStone.ClientArchive verify NAME.ssclient
            SoloStone.ClientArchive restore NAME.ssclient NEW_FOLDER
            Keep the .ssclient and .sha256 files together in your private storage.
            """);
        return 0;
    }
    var metadata = args switch
    {
        ["capture", var folder, var destination] => ClientArchive.Capture(folder, destination, Progress, stopped.Token),
        ["verify", var file] => ClientArchive.Open(file, null, Progress, stopped.Token),
        ["restore", var file, var folder] => ClientArchive.Open(file, folder, Progress, stopped.Token),
        _ => throw new ArgumentException("Use --help for archive commands.")
    };
    Console.WriteLine($"OK {metadata.Client} files={metadata.Files.Count} bytes={metadata.Bytes}");
    return 0;
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
