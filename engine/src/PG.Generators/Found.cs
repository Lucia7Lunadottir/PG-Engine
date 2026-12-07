using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace PG.Generators
{
    /// <summary>
    /// Что нашлось в одном месте кода: готовый текст и замечания. Сравнивается по содержанию, поэтому
    /// компилятор не пересчитывает то, что не менялось. Здесь нельзя хранить ISymbol: он держал бы в памяти весь проект.
    /// </summary>
    internal sealed class Found : IEquatable<Found>
    {
        public static readonly Found Nothing = new Found("", "", Array.Empty<Diagnostic>());

        public Found(string registration, string source, IReadOnlyList<Diagnostic> problems, string part = "")
        {
            Registration = registration;
            Source = source;
            Problems = problems;
            Part = part;
        }

        public string Registration { get; }
        public string Source { get; }

        /// <summary>Вторая половина struct: лежит в своём пространстве имён, поэтому отдельно.</summary>
        public string Part { get; }
        public IReadOnlyList<Diagnostic> Problems { get; }

        public bool Equals(Found? other) =>
            other != null && Registration == other.Registration && Source == other.Source && Part == other.Part && Problems.SequenceEqual(other.Problems);

        public override bool Equals(object? obj) => Equals(obj as Found);

        public override int GetHashCode() => Registration.GetHashCode() ^ Source.GetHashCode();
    }
}
