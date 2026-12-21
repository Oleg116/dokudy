namespace Dokudy.Api;

public static class DotEnv
{
    /// <summary>Loads .env from the content root or the nearest parent folder. Real environment variables take precedence.</summary>
    public static void AddDotEnv(this WebApplicationBuilder builder)
    {
        for (var dir = new DirectoryInfo(builder.Environment.ContentRootPath); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, ".env");
            if (!File.Exists(path))
                continue;

            foreach (var line in File.ReadLines(path))
            {
                if (line.TrimStart().StartsWith('#') || line.Split('=', 2) is not [var name, var value])
                    continue;
                if (string.IsNullOrEmpty(builder.Configuration[name.Trim()]))
                    builder.Configuration[name.Trim()] = value.Trim().Trim('"', '\'');
            }
            return;
        }
    }
}
