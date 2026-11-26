using Avalonia.Controls;

namespace ThixPdf.Pages;

/// <summary>A tab of Einstellungen that an app adds (<see cref="DocumentApplication.CreateSettingsTabs"/>): its id (for <see cref="SettingsPage.ShowTab"/>), header and content.</summary>
public sealed record SettingsTab(string Id, string Header, Func<Control> Create);
