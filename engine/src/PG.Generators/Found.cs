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

        public Found(string registration, string source, IReadOnlyList<Diagnostic> problems)
        {
            Registration = registration;
            Source = source;
            Problems = problems;
        }

        public string Registration { get; }
        public string Source { get; }
        public IReadOnlyList<Diagnostic> Problems { get; }

        public bool Equals(Found? other) =>
            other != null && Registration == other.Registration && Source == other.Source && Problems.SequenceEqual(other.Problems);

        public override bool Equals(object? obj) => Equals(obj as Found);

        public override int GetHashCode() => Registration.GetHashCode() ^ Source.GetHashCode();
    }
}
