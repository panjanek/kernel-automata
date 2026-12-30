Gpu.Init(); Console.WriteLine(Gpu.Info());
switch (args.Length > 0 ? args[0] : "test")
{
    case "test": Tests.Convolution(); break;
    case "bench": Tests.Bench(); break;
    case "replay": Replay.All(args[1], args[2], int.Parse(args[3]), args.Length > 4 ? args[4] : null); break;
    case "v1exact": foreach (var f in args[3].Split(',')) { var r = SimR.Load(Path.Combine(args[1], f + ".json")); Console.WriteLine(f); V1Bench.Run(r.size, r.channels.Length, int.Parse(args[4]) - 1, r, Path.Combine(args[2], f + "-v1exact.png")); } break;
    case "search": foreach (var c in args[2].Split(',')) Search.Run(args[1], int.Parse(c), int.Parse(args[3]), int.Parse(args[4]), args[5] + "_c" + c, int.Parse(args[6]), args.Length > 7 ? args[7] : null); break;
    case "scale": Search.Scale(args[1], args[2], args[3], int.Parse(args[4])); break;
    case "chiral": foreach (var n in args[2].Split(',')) Search.Chiral(args[1], n, args[3], int.Parse(args[4]), float.Parse(args[5]), args[6]); break;
    case "det": Det.Run(args[1], args[2], int.Parse(args[3])); break;
    case "v1bench": Tests.V1(); break;
}
