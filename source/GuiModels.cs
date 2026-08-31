namespace RuneRewardScanner;

internal sealed record GuiOffer(
    string RewardText,
    string Name,
    int Count,
    double? PriceEx,
    string PriceText,
    int Size,
    string Runes,
    string Description);

internal sealed record GuiMonolithSummary(
    string Entity,
    int Holes,
    int AnchorIndex,
    string AnchorName,
    int AnchorPosition,
    bool Unique,
    bool Collected,
    bool PositionValid,
    float WorldX,
    float WorldY,
    float WorldZ,
    float GridX,
    float GridY,
    List<GuiOffer> Offers,
    string BestReward,
    double? BestPriceEx,
    string BestPriceText);
