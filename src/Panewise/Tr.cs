using System;
using System.Windows.Markup;
using Panewise.Core;

namespace Panewise;

/// <summary>Vertaalde tekst in XAML: <c>Text="{l:Tr Layouts.Title}"</c>. Bij een andere taal worden de vensters opnieuw geopend.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class Tr : MarkupExtension
{
    public Tr() { }
    public Tr(string key) => Key = key;

    [ConstructorArgument("key")] public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Text.Get(Key);
}
