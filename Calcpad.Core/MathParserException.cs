using System;

namespace Calcpad.Core
{
    public class MathParserException : Exception
    {
        internal int? LineOffset { get; set; }

        internal MathParserException(string message) : base(message) { }
    }
}
