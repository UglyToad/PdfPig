namespace UglyToad.PdfPig.Fonts.Type1.CharStrings.Commands.Arithmetic
{
    using System;

    /// <summary>
    /// Calls a subroutine with index from the subroutines array in the Private dictionary.
    /// </summary>
    internal static class CallSubrCommand
    {
        public const string Name = "callsubr";

        public static readonly byte First = 10;
        public static readonly byte? Second = null;
        
        public static bool TakeFromStackBottom { get; } = false;
        public static bool ClearsOperandStack { get; } = false;
        
        public static LazyType1Command Lazy { get; } = new LazyType1Command(Name, Run);

        // Real fonts nest subroutines a few levels at most; the cap stops a self-calling subroutine overflowing the stack.
        private const int MaxSubroutineDepth = 16;

        // Per glyph; stops a subroutine that calls another thousands of times (at each level) running for hours.
        // The busiest glyph in the test corpus runs ~500.
        private const int MaxSubroutineCommands = 100_000;

        public static void Run(Type1BuildCharContext context)
        {
            var index = (int)context.Stack.PopTop();

            var subroutine = context.Subroutines[index];

            if (++context.SubroutineDepth > MaxSubroutineDepth)
            {
                throw new InvalidOperationException($"Type 1 subroutines nested deeper than {MaxSubroutineDepth} levels.");
            }

            context.SubroutineCommandCount += subroutine.Commands.Count;
            if (context.SubroutineCommandCount > MaxSubroutineCommands)
            {
                throw new InvalidOperationException($"Type 1 glyph ran more than {MaxSubroutineCommands} subroutine commands.");
            }

            foreach (var command in subroutine.Commands)
            {
                if (command.TryGetFirst(out var num))
                {
                    context.Stack.Push(num);
                }
                else if (command.TryGetSecond(out var lazyCommand))
                {
                    lazyCommand.Run(context);
                }
            }

            context.SubroutineDepth--;
        }
    }
}
