using System;

[AttributeUsage(AttributeTargets.Field)]
public sealed class MiniGolfFoldoutAttribute : Attribute
{
    public string Title { get; }

    public MiniGolfFoldoutAttribute(string title)
    {
        Title = title;
    }
}
