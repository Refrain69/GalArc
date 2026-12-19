using System;

namespace GalArc.Models.Formats.Commons;

[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
internal sealed class OptionViewAttribute(Type viewType) : Attribute
{
    public Type ViewType { get; } = viewType;
}
