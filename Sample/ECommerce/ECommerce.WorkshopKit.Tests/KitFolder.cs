namespace ECommerce.WorkshopKit.Tests;

public static class KitFolder
{
    public static readonly string Sample = Find();

    public static string PathOf(params string[] parts) =>
        Path.Combine([Sample, .. parts]);

    private static string Find()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "ECommerce.slnx")))
            folder = folder.Parent;

        return folder?.FullName ?? throw new InvalidOperationException("Sample/ECommerce not found above the test output");
    }
}
