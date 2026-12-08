using System;
using System.Windows.Markup;
using Panewise.Core;

namespace Panewise;

/// <summary>Translated text in XAML: <c>Text="{l:Tr Layouts.Title}"</c>. When the language changes, windows are reopened.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class Tr : MarkupExtension
{
    public Tr() { }
    public Tr(string key) => Key = key;

    [ConstructorArgument("key")] public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Text.Get(Key);
}
