using System.Text;
using LGS.Cli;

Console.OutputEncoding = Encoding.UTF8;
var root = new DirectoryInfo(Directory.GetCurrentDirectory());
while (root is not null && !File.Exists(Path.Combine(root.FullName, "LootGoblinsStash.sln")))
{
    root = root.Parent;
}

if (root is null)
{
    Console.Error.WriteLine("Run this from inside the loot-goblins-stash repository.");
    return 2;
}

return SackCommand.Run(args, Path.Combine(root.FullName, "data"), Console.Out);
