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

var dataRoot = Path.Combine(root.FullName, "data");
return args switch
{
    ["dungeon", ..] => DungeonCommand.Run(args[1..], dataRoot, Console.Out),
    ["squad", ..] => SquadCommand.Run(args[1..], dataRoot, Console.Out),
    ["play" or "replay" or "check", ..] => RunCommand.Run(args, dataRoot, Console.Out),
    ["raid", ..] => RaidCommand.Run(args[1..], dataRoot, Console.Out),
    ["game", ..] => GameCommand.Run(args[1..], dataRoot, Console.Out),
    _ => SackCommand.Run(args, dataRoot, Console.Out),
};
