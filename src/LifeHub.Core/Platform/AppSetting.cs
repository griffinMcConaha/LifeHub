namespace LifeHub.Core.Platform;

/// <summary>Owner-editable settings stored as key/value pairs (collection target, toggles…).</summary>
public class AppSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public static class SettingKeys
{
    public const string CollectionTarget = "mediavault.collectionTarget";
    public const string PushToDiscogs = "mediavault.pushToDiscogs";
    public const string SampleDataRemoved = "mediavault.sampleDataRemoved";
    public const string PriceRefreshLastRun = "mediavault.priceRefreshLastRun";
    public const string PriceRefreshStatus = "mediavault.priceRefreshStatus";
    public const string BackupRequestedAt = "platform.backupRequestedAt";
}
