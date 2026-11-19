using System;
using System.Collections.Generic;

namespace DataEditor.App.Services
{
    public sealed class CommandLine
    {
        public bool Mcp { get; private set; }
        public bool SelfTest { get; private set; }
        public string? Data { get; private set; }
        public string? Schema { get; private set; }

        public static CommandLine Parse(string[] args)
        {
            var cli = new CommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--mcp":
                        cli.Mcp = true;
                        break;
                    case "--selftest":
                        cli.SelfTest = true;
                        break;
                    case "--data":
                        cli.Data = Next(args, ref i, "--data");
                        break;
                    case "--schema":
                        cli.Schema = Next(args, ref i, "--schema");
                        break;
                }
            }
            return cli;
        }

        private static string Next(IReadOnlyList<string> args, ref int index, string option)
        {
            if (index + 1 >= args.Count)
                throw new ArgumentException(option + " 需要一个路径参数");
            index++;
            return args[index];
        }
    }
}
