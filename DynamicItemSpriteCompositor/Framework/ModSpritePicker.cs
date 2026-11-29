using DynamicItemSpriteCompositor.Models;
using Force.DeepCloner;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Menus;
using StardewValley.TokenizableStrings;

namespace DynamicItemSpriteCompositor.Framework;

internal record DisplayInfo(Texture2D Icon, Rectangle IconSourceRect)
{
    internal float Scale { get; set; } = 64f / IconSourceRect.Height;
    internal float XOffset { get; set; } = (float)((64 - IconSourceRect.Width * (64f / IconSourceRect.Height)) / 2);
    internal float YOffset { get; set; } = 0f;
    internal float Rotation { get; set; } = 0f;
    internal bool Chosen { get; set; } = false;
    internal DisplayInfo? PreserveIcon { get; set; } = null;

    internal void DrawIcon(SpriteBatch b, Rectangle bounds, int PaddingX, int PaddingY)
    {
        b.Draw(
            Icon,
            new(
                bounds.X + PaddingX + ModSpritePicker.PADDING + XOffset,
                bounds.Y + PaddingY + ModSpritePicker.PADDING + YOffset
            ),
            IconSourceRect,
            Color.White,
            Rotation,
            Vector2.Zero,
            Scale,
            SpriteEffects.None,
            1f
        );
        if (ModEntry.config.Data.SubIconDisplay != SubIconDisplayMode.None)
            PreserveIcon?.DrawIcon(b, bounds, PaddingX, PaddingY);
    }
}

internal sealed record AtlasPickDisplayInfo(
    Texture2D Icon,
    Rectangle IconSourceRect,
    string Label,
    int DisplayIdx,
    ItemSpriteRuleAtlas Atlas,
    IGameContentHelper Content,
    Texture2D IconError,
    Rectangle IconErrorSourceRect
) : DisplayInfo(Icon, IconSourceRect)
{
    internal Texture2D? IconCurrent { get; private set; } = null!;
    internal Rectangle IconCurrentSourceRect { get; private set; } = Rectangle.Empty;
    private bool? labelTooLong = null;
    internal Vector2 LabelSize { get; private set; } = Vector2.Zero;

    internal void UpdateIconCurrent()
    {
        if (Atlas.Enabled)
        {
            IconCurrent = Content.Load<Texture2D>(Atlas.ChosenSourceTexture.SourceTextureAsset);
            IconCurrentSourceRect = ItemSpriteComp.GetSourceRectForIndex(
                IconCurrent.ActualWidth,
                DisplayIdx,
                new(IconSourceRect.Width, IconSourceRect.Height)
            );
        }
        else
        {
            IconCurrent = IconError;
            IconCurrentSourceRect = IconErrorSourceRect;
        }
    }

    internal bool CheckLabelTooLong(int allowedLength)
    {
        if (labelTooLong.HasValue)
            return labelTooLong.Value;
        LabelSize = Game1.smallFont.MeasureString(Label);
        labelTooLong = LabelSize.X > allowedLength;
        ModEntry.Log($"labelTooLong: {labelTooLong} {LabelSize.X} > {allowedLength}");
        return labelTooLong.Value;
    }
}

internal class RelativeCC(Rectangle bounds, string name) : ClickableComponent(bounds, name)
{
    protected static readonly Rectangle MenuRectInset = new(0, 320, 60, 60);
    protected static readonly Rectangle MenuRectRaised = new(64, 320, 60, 60);

    internal int BaseX { get; set; } = 0;
    internal int BaseY { get; set; } = 0;

    internal int PaddingX { get; set; } = 0;
    internal int PaddingY { get; set; } = 0;

    public void Reposition(int x, int y)
    {
        bounds.X = BaseX + x;
        bounds.Y = BaseY + y;
    }

    public virtual void Draw(SpriteBatch b) { }

    public virtual void Draw(SpriteBatch b, DisplayInfo display) { }
}

internal sealed class AtlasPickCC(Rectangle bounds, string name) : RelativeCC(bounds, name)
{
    private RenderTarget2D? marqueeTarget = null;
    private const int MARQUEE_PROG_INIT = 0;
    private int marqueeProg = 0;

    public bool Hover(int x, int y)
    {
        if (marqueeTarget is null)
        {
            return containsPoint(x, y);
        }
        if (containsPoint(x, y))
        {
            int allowedWidth = bounds.Width - (PaddingX * 2 + (ModSpritePicker.PADDING * 2 + 64) * 2);
            if (marqueeProg <= marqueeTarget.Width - allowedWidth + ModSpritePicker.PADDING * 2)
                marqueeProg++;
            return true;
        }
        else
        {
            marqueeProg = MARQUEE_PROG_INIT;
            return false;
        }
    }

    public override void Draw(SpriteBatch b, DisplayInfo display)
    {
        if (!visible)
        {
            return;
        }

        AtlasPickDisplayInfo aDisplay = (AtlasPickDisplayInfo)display;

        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            MenuRectInset,
            bounds.X + PaddingX,
            bounds.Y + PaddingY,
            bounds.Width - PaddingX,
            bounds.Height - PaddingY,
            Color.White,
            drawShadow: false
        );
        if (aDisplay.IconCurrent != null)
        {
            b.Draw(
                aDisplay.IconCurrent,
                new(
                    bounds.X + PaddingX + ModSpritePicker.PADDING * 2 + 64 + aDisplay.XOffset,
                    bounds.Y + PaddingY + ModSpritePicker.PADDING
                ),
                aDisplay.IconCurrentSourceRect,
                Color.White,
                0,
                Vector2.Zero,
                aDisplay.Scale,
                SpriteEffects.None,
                1f
            );
        }
        aDisplay.DrawIcon(b, bounds, PaddingX, PaddingY);

        int allowedWidth = bounds.Width - (PaddingX * 2 + (ModSpritePicker.PADDING * 2 + 64) * 2);
        if (aDisplay.CheckLabelTooLong(allowedWidth))
        {
            // draw onto texture for marqueeing
            if (marqueeTarget == null || marqueeTarget.IsDisposed)
            {
                marqueeProg = MARQUEE_PROG_INIT;
                RenderTarget2D? wasRenderTarget;
                {
                    RenderTargetBinding[] wasRenderTargets = Game1.graphics.GraphicsDevice.GetRenderTargets();
                    wasRenderTarget =
                        wasRenderTargets.Length > 0 ? wasRenderTargets[0].RenderTarget as RenderTarget2D : null;
                }
                marqueeTarget = new(
                    Game1.graphics.GraphicsDevice,
                    (int)MathF.Ceiling(aDisplay.LabelSize.X),
                    (int)MathF.Ceiling(aDisplay.LabelSize.Y),
                    false,
                    SurfaceFormat.Color,
                    DepthFormat.None,
                    0,
                    RenderTargetUsage.DiscardContents
                );
                Game1.SetRenderTarget(marqueeTarget);

                SpriteBatch renderBatch = new(Game1.graphics.GraphicsDevice);
                try
                {
                    renderBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointClamp);
                    Game1.graphics.GraphicsDevice.Clear(Color.Transparent);
                    Utility.drawTextWithShadow(
                        renderBatch,
                        aDisplay.Label,
                        Game1.smallFont,
                        Vector2.Zero,
                        Game1.textColor
                    );
                    renderBatch.End();
                }
                finally
                {
                    Game1.SetRenderTarget(wasRenderTarget);
                    renderBatch.Dispose();
                }
            }
            b.Draw(
                marqueeTarget,
                new Vector2(
                    bounds.X + PaddingX + (ModSpritePicker.PADDING * 2 + 64) * 2,
                    bounds.Y + PaddingY + ModSpritePicker.PADDING + 18
                ),
                new Rectangle(
                    Math.Max(marqueeProg, 0),
                    0,
                    Math.Min(allowedWidth, marqueeTarget.Width - marqueeProg),
                    marqueeTarget.Height
                ),
                Color.White,
                0f,
                Vector2.Zero,
                1f,
                SpriteEffects.None,
                1f
            );
        }
        else
        {
            Utility.drawTextWithShadow(
                b,
                aDisplay.Label,
                Game1.smallFont,
                new(
                    bounds.X + PaddingX + (ModSpritePicker.PADDING * 2 + 64) * 2,
                    bounds.Y + PaddingY + ModSpritePicker.PADDING + 18
                ),
                Game1.textColor
            );
        }
    }
}

internal sealed class TexturePicksCC(Rectangle bounds, string name) : RelativeCC(bounds, name)
{
    public override void Draw(SpriteBatch b, DisplayInfo display)
    {
        if (!visible)
        {
            return;
        }

        IClickableMenu.drawTextureBox(
            b,
            Game1.menuTexture,
            display.Chosen ? MenuRectInset : MenuRectRaised,
            bounds.X + PaddingX,
            bounds.Y + PaddingY,
            bounds.Width - PaddingX,
            bounds.Height - PaddingY,
            Color.White,
            drawShadow: false
        );
        display.DrawIcon(b, bounds, PaddingX, PaddingY);
    }
}

internal sealed class ArrowCC(Rectangle bounds, string name) : RelativeCC(bounds, name)
{
    internal Rectangle CursorsSourceRect { get; set; }

    public override void Draw(SpriteBatch b)
    {
        if (!visible)
        {
            return;
        }
        Color clr = Color.White;

        b.Draw(
            Game1.mouseCursors,
            new(bounds.X, bounds.Y, 64, 64),
            CursorsSourceRect,
            clr,
            0,
            Vector2.Zero,
            SpriteEffects.None,
            1f
        );
    }
}

internal sealed class CycleboxCC<TEnum>(Rectangle bounds, string name, TEnum defaultValue, List<TEnum> orderedEnums)
    : RelativeCC(bounds, name)
{
    private static readonly Rectangle CursorsButtonRectA = new(403, 373, 9, 9);
    private static readonly Rectangle CursorsButtonRectB = new(432, 439, 9, 9);
    private Rectangle CursorsButtonRect = CursorsButtonRectA;
    internal EventHandler<TEnum>? StateChanged;
    internal TEnum State => orderedEnums[index];

    internal int index = orderedEnums.IndexOf(defaultValue);

    internal void Toggle()
    {
        index += 1;
        index %= orderedEnums.Count;
        StateChanged?.Invoke(this, State);
        optionMessage = ModEntry.translation.Get($"config.SubIconDisplay.{State}.name");
        optionTooltip = ModEntry.translation.Get($"config.SubIconDisplay.{State}.desc");
    }

    internal string? Hover(int x, int y)
    {
        if (containsPoint(x, y))
        {
            CursorsButtonRect = CursorsButtonRectB;
            return optionTooltip;
        }
        else
        {
            CursorsButtonRect = CursorsButtonRectA;
            return null;
        }
    }

    internal string message = ModEntry.translation.Get("config.SubIconDisplay.name");
    private string optionMessage = ModEntry.translation.Get($"config.SubIconDisplay.{defaultValue}.name");
    private string optionTooltip = ModEntry.translation.Get($"config.SubIconDisplay.{defaultValue}.desc");
    private Vector2 messageSize = Vector2.Zero;
    private Vector2 optionMessageSize = Vector2.Zero;

    public override void Draw(SpriteBatch b)
    {
        if (!visible)
        {
            return;
        }
        IClickableMenu.drawTextureBox(
            b,
            Game1.mouseCursors,
            CursorsButtonRect,
            bounds.X,
            bounds.Y,
            bounds.Width,
            bounds.Height,
            Color.White,
            scale: 4f,
            drawShadow: false
        );
        Utility.drawTextWithShadow(
            b,
            message,
            Game1.smallFont,
            new(bounds.X + ModSpritePicker.PADDING, bounds.Bottom - messageSize.Y - 14),
            Game1.textColor
        );
        Utility.drawTextWithShadow(
            b,
            optionMessage,
            Game1.smallFont,
            new(
                bounds.X + ModSpritePicker.PADDING + messageSize.X + ModSpritePicker.PADDING,
                bounds.Bottom - optionMessageSize.Y - 14
            ),
            Game1.textColor
        );
    }

    internal void RemeasureBounds()
    {
        messageSize = Game1.smallFont.MeasureString(message);
        optionMessageSize = Vector2.Zero;
        foreach (TEnum enumVal in orderedEnums)
        {
            Vector2 enumValSize = Game1.smallFont.MeasureString(
                ModEntry.translation.Get($"config.SubIconDisplay.{enumVal}.name")
            );
            if (enumValSize.X > optionMessageSize.X)
            {
                optionMessageSize = enumValSize;
            }
        }
        bounds.Width = (int)(optionMessageSize.X + messageSize.X + ModSpritePicker.PADDING * 4);
    }

    internal void UpdateTranslationMessages()
    {
        message = ModEntry.translation.Get("config.SubIconDisplay.name");
        optionMessage = ModEntry.translation.Get($"config.SubIconDisplay.{State}.name");
        optionTooltip = ModEntry.translation.Get($"config.SubIconDisplay.{State}.desc");
        RemeasureBounds();
    }
}

internal sealed class ModSpritePicker : IClickableMenu
{
    internal const int MARGIN = 16;
    internal const int PADDING = 8;

    internal const int ATLAS_ROW_CNT = 6;
    internal const int ATLAS_COL_CNT = 2;
    internal const int TEXTURE_ROW_CNT = 6;
    internal const int TEXTURE_COL_CNT = 9;

    internal static readonly Rectangle MenuRectBG = new(0, 256, 60, 60);

    private readonly IModHelper helper;
    private readonly ModConfigHelper config;
    internal readonly List<ModProidedDataHolder> modDataHolders;
    private readonly Action<ItemSpriteRuleAtlas, bool> updateForRuleAtlas;

    private int CurrentModIdx
    {
        get => field;
        set
        {
            field = value;
            PopulateDisplayData();
        }
    } = -1;
    private ModProidedDataHolder? CurrentMod =>
        (CurrentModIdx < 0 || CurrentModIdx >= modDataHolders.Count) ? null : modDataHolders[CurrentModIdx];

    private readonly List<RelativeCC> AtlasPicks = [];
    private int AtlasPicksDisplayIdx = 0;
    private readonly List<DisplayInfo> AtlasPicksDisplay = [];

    private int AtlasCurrIdx = 0;

    private readonly List<RelativeCC> TexturePicks = [];
    private int TexturePicksDisplayIdx = 0;
    private readonly List<List<DisplayInfo>> TexturePicksDisplayAll = [];
    private List<DisplayInfo> TexturePicksDisplayCurr => TexturePicksDisplayAll[AtlasCurrIdx];

    private readonly ArrowCC Mod_L = new(new(0, 0, 64, 64), "Mod_L") { CursorsSourceRect = new(0, 256, 64, 64) };
    private readonly ArrowCC Mod_R = new(new(0, 0, 64, 64), "Mod_R") { CursorsSourceRect = new(0, 192, 64, 64) };

    private readonly CycleboxCC<SubIconDisplayMode> SubIconDisplay;
    private readonly string versionString;
    private Vector2 versionStringSize;

    private string? hoverText = null;

    internal ModSpritePicker(
        IModHelper helper,
        ModConfigHelper config,
        string versionString,
        IReadOnlyDictionary<IAssetName, ModProidedDataHolder> modDataAssets,
        Action<ItemSpriteRuleAtlas, bool> updateForRuleAtlas
    )
        : base(
            Game1.viewport.X + 96,
            Game1.viewport.Y + 96,
            (64 + PADDING * 3) * TEXTURE_COL_CNT + MARGIN * 2 + PADDING,
            (64 + PADDING * 3) * TEXTURE_ROW_CNT + MARGIN * 3,
            showUpperRightCloseButton: false
        )
    {
        this.helper = helper;
        this.config = config;
        this.versionString = versionString;
        this.modDataHolders = modDataAssets.Values.ToList();
        this.updateForRuleAtlas = updateForRuleAtlas;

        Mod_L.BaseX = 0;
        Mod_L.BaseY = -48 - PADDING;
        Mod_R.BaseX = width - 64;
        Mod_R.BaseY = Mod_L.BaseY;

        int cellWidth = (64 + PADDING * 3) * TEXTURE_COL_CNT / 2;
        int cellHeight = 64 + PADDING * 3;
        int myID = 0;
        int row = 0;
        int col = 0;

        for (int i = 0; i < (ATLAS_COL_CNT * ATLAS_ROW_CNT); i++)
        {
            row = i / ATLAS_COL_CNT;
            col = i % ATLAS_COL_CNT;
            myID = 100 + i;
            AtlasPicks.Add(
                new AtlasPickCC(new(0, 0, cellWidth, cellHeight), $"AtlasPicks_{i}")
                {
                    BaseX = MARGIN + cellWidth * col,
                    BaseY = MARGIN + cellHeight * row,
                    PaddingX = PADDING / 2,
                    PaddingY = PADDING,
                    myID = myID,
                    upNeighborID = row > 0 ? myID - ATLAS_COL_CNT : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                    leftNeighborID = col > 0 ? myID - 1 : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                    rightNeighborID = col < ATLAS_COL_CNT - 1 ? myID + 1 : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                    downNeighborID =
                        row < ATLAS_ROW_CNT - 1 ? myID + ATLAS_COL_CNT : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                }
            );
        }

        SubIconDisplay = new(
            new Rectangle(0, 0, width - MARGIN * 2, 64),
            "SubIconDisplay",
            ModEntry.config.Data.SubIconDisplay,
            Enum.GetValues<SubIconDisplayMode>().ToList()
        )
        {
            BaseX = PADDING,
            BaseY = height,
            upNeighborID = AtlasPicks.LastOrDefault()?.myID ?? ClickableComponent.ID_ignore,
            leftNeighborID = ClickableComponent.ID_ignore,
            rightNeighborID = ClickableComponent.ID_ignore,
            downNeighborID = ClickableComponent.ID_ignore,
            myID = 1001,
        };
        SubIconDisplay.StateChanged += OnSubIconDisplayChanged;

        cellWidth = 64 + PADDING * 2;
        cellHeight = 64 + PADDING * 2;
        for (int i = 0; i < (TEXTURE_COL_CNT * TEXTURE_ROW_CNT); i++)
        {
            row = i / TEXTURE_COL_CNT;
            col = i % TEXTURE_COL_CNT;
            myID = 200 + i;
            TexturePicks.Add(
                new TexturePicksCC(new(0, 0, PADDING + cellWidth, PADDING + cellHeight), $"TexturePicks_{i}")
                {
                    BaseX = MARGIN + (PADDING + cellWidth) * col,
                    BaseY = MARGIN + (PADDING + cellHeight) * row,
                    PaddingX = PADDING / 2,
                    PaddingY = PADDING / 2,
                    myID = myID,
                    upNeighborID = row > 0 ? myID - TEXTURE_COL_CNT : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                    upNeighborImmutable = true,
                    leftNeighborID = col > 0 ? myID - 1 : ClickableComponent.ID_ignore,
                    rightNeighborID = col < TEXTURE_COL_CNT - 1 ? myID + 1 : ClickableComponent.ID_ignore,
                    downNeighborID =
                        row < TEXTURE_ROW_CNT ? myID + TEXTURE_COL_CNT : ClickableComponent.CUSTOM_SNAP_BEHAVIOR,
                    downNeighborImmutable = true,
                }
            );
        }

        helper.ConsoleCommands.Add(
            "disco-pick",
            "Configure which sprite is being used for each content pack.",
            ConsolePickUI
        );
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.Content.LocaleChanged += OnLocaleChanged;
    }

    private void OnSubIconDisplayChanged(object? sender, SubIconDisplayMode state)
    {
        ModEntry.config.Data.SubIconDisplay = state;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        config.SetupGMCM(this);
        SubIconDisplay.RemeasureBounds();
        versionStringSize = Game1.smallFont.MeasureString(versionString);
    }

    private void OnLocaleChanged(object? sender, LocaleChangedEventArgs e)
    {
        SubIconDisplay.UpdateTranslationMessages();
    }

    public static void DrawWithDisplayInfo(
        SpriteBatch b,
        List<RelativeCC> picks,
        List<DisplayInfo> displays,
        int start,
        int chosen = -1
    )
    {
        int length = Math.Min(picks.Count, displays.Count - start);
        for (int i = 0; i < length; i++)
        {
            RelativeCC pick = picks[i];
            DisplayInfo disp = displays[start + i];
            disp.Chosen = chosen == start + i;
            pick.Draw(b, disp);
        }
    }

    public static bool TryCheckBounds(
        List<RelativeCC> picks,
        List<DisplayInfo> displays,
        int start,
        int x,
        int y,
        out int index
    )
    {
        index = -1;
        int length = Math.Min(picks.Count, displays.Count - start);
        for (int i = start; i < length; i++)
        {
            RelativeCC pick = picks[i];
            if (pick.bounds.Contains(x, y))
            {
                index = i;
                return true;
            }
        }
        return false;
    }

    public override void draw(SpriteBatch b)
    {
        if (GetParentMenu() is TitleMenu titleMenu)
        {
            b.Draw(
                Game1.mouseCursors,
                new Rectangle(
                    0,
                    (int)(-300 * TitleMenu.pixelZoom - titleMenu.viewportY * 0.66f),
                    titleMenu.width,
                    300 * TitleMenu.pixelZoom + titleMenu.height - 120 * TitleMenu.pixelZoom
                ),
                new Rectangle(703, 1912, 1, 264),
                Color.White
            );
        }

        drawTextureBox(
            b,
            Game1.menuTexture,
            MenuRectBG,
            xPositionOnScreen,
            yPositionOnScreen + height - 16,
            width,
            88,
            Color.White
        );
        Utility.drawTextWithShadow(
            b,
            versionString,
            Game1.smallFont,
            new Vector2(
                xPositionOnScreen + width - versionStringSize.X - MARGIN - PADDING,
                SubIconDisplay.bounds.Bottom - versionStringSize.Y - 14
            ),
            Game1.textColor
        );

        drawTextureBox(
            b,
            Game1.menuTexture,
            MenuRectBG,
            xPositionOnScreen,
            yPositionOnScreen,
            width,
            height,
            Color.White
        );

        DrawCurrentModPick(b);

        SubIconDisplay.Draw(b);
        if (hoverText != null)
            drawHoverText(b, hoverText, Game1.smallFont);
        drawMouse(b, ignore_transparency: true);
    }

    private void DrawCurrentModPick(SpriteBatch b)
    {
        if (CurrentMod == null)
        {
            b.DrawString(
                Game1.dialogueFont,
                ModEntry.translation.Get("config.NoPack.name"),
                new(xPositionOnScreen + 20, yPositionOnScreen + 20),
                Game1.textColor
            );
            return;
        }

        if (AtlasCurrIdx < 0)
        {
            SpriteText.drawStringWithScrollCenteredAt(
                b,
                CurrentMod.Mod.Name,
                xPositionOnScreen + width / 2,
                yPositionOnScreen - 48
            );

            if (modDataHolders.Count > 1)
            {
                Mod_L.Draw(b);
                Mod_R.Draw(b);
            }
            DrawWithDisplayInfo(b, AtlasPicks, AtlasPicksDisplay, AtlasPicksDisplayIdx);
        }
        else
        {
            AtlasPickDisplayInfo aDisplay = (AtlasPickDisplayInfo)AtlasPicksDisplay[AtlasCurrIdx];
            SpriteText.drawStringWithScrollCenteredAt(
                b,
                $"{CurrentMod.Mod.Name} - {aDisplay.Label}",
                xPositionOnScreen + width / 2,
                yPositionOnScreen - 48
            );

            ItemSpriteRuleAtlas atlas = aDisplay.Atlas;
            DrawWithDisplayInfo(
                b,
                TexturePicks,
                TexturePicksDisplayCurr,
                TexturePicksDisplayIdx,
                atlas.Enabled ? atlas.ChosenIdx + 1 : 0
            );
        }
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (SubIconDisplay.bounds.Contains(x, y))
        {
            SubIconDisplay.Toggle();
            return;
        }
        if (AtlasCurrIdx < 0)
        {
            if (modDataHolders.Count > 1)
            {
                if (Mod_L.bounds.Contains(x, y))
                {
                    PrevMod();
                    return;
                }
                else if (Mod_R.bounds.Contains(x, y))
                {
                    NextMod();
                    return;
                }
            }
            if (TryCheckBounds(AtlasPicks, AtlasPicksDisplay, AtlasPicksDisplayIdx, x, y, out int index))
            {
                AtlasCurrIdx = index;
                TexturePicksDisplayIdx = 0;
                snapToDefaultClickableComponent();
                Game1.playSound("bigSelect");
                return;
            }
        }
        else
        {
            if (TryCheckBounds(TexturePicks, TexturePicksDisplayCurr, TexturePicksDisplayIdx, x, y, out int index))
            {
                AtlasPickDisplayInfo atlasPickDisplay = (AtlasPickDisplayInfo)AtlasPicksDisplay[AtlasCurrIdx];
                ItemSpriteRuleAtlas ruleAtlas = atlasPickDisplay.Atlas;
                index -= 1;
                if (index < 0)
                {
                    ruleAtlas.Enabled = false;
                    updateForRuleAtlas(ruleAtlas, true);
                }
                else if (index != ruleAtlas.ChosenIdx || !ruleAtlas.Enabled)
                {
                    bool enabledStatusChanged = !ruleAtlas.Enabled;
                    ruleAtlas.Enabled = true;
                    ruleAtlas.ChosenIdx = index;
                    updateForRuleAtlas(ruleAtlas, enabledStatusChanged);
                }
                atlasPickDisplay.UpdateIconCurrent();
                Game1.playSound("smallSelect");
            }
            else
            {
                AtlasCurrIdx = -1;
                snapToDefaultClickableComponent();
                Game1.playSound("bigDeSelect");
            }
            return;
        }
        base.receiveLeftClick(x, y, playSound);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (AtlasCurrIdx >= 0 && key != Keys.None && Game1.options.doesInputListContain(Game1.options.menuButton, key))
        {
            AtlasCurrIdx = -1;
            snapToDefaultClickableComponent();
            Game1.playSound("bigDeSelect");
            return;
        }
        base.receiveKeyPress(key);
    }

    public override void receiveGamePadButton(Buttons button)
    {
        if (AtlasCurrIdx == -1)
        {
            switch (button)
            {
                case Buttons.LeftShoulder:
                    PrevMod();
                    snapToDefaultClickableComponent();
                    return;
                case Buttons.RightShoulder:
                    NextMod();
                    snapToDefaultClickableComponent();
                    return;
            }
        }
        base.receiveGamePadButton(button);
    }

    public override void performHoverAction(int x, int y)
    {
        if (AtlasCurrIdx == -1)
        {
            foreach (RelativeCC relativeCC in AtlasPicks)
            {
                if ((relativeCC as AtlasPickCC)?.Hover(x, y) ?? false)
                    break;
            }
        }
        hoverText = SubIconDisplay.Hover(x, y);
    }

    public override void receiveScrollWheelAction(int direction)
    {
        ScrollGrid(direction);
        base.receiveScrollWheelAction(direction);
    }

    protected override void customSnapBehavior(int direction, int oldRegion, int oldID)
    {
        if (AtlasCurrIdx == -1)
        {
            if (oldID >= 100 && oldID < 100 + ATLAS_COL_CNT)
            {
                this.ScrollGrid(1);
                return;
            }
            else if (oldID >= 100 + ATLAS_COL_CNT * (ATLAS_ROW_CNT - 1))
            {
                if (!this.ScrollGrid(-1))
                {
                    currentlySnappedComponent = getComponentWithID(SubIconDisplay.myID);
                    snapCursorToCurrentSnappedComponent();
                }
                return;
            }
        }
        else
        {
            if (oldID >= 200 && oldID < 200 + TEXTURE_COL_CNT)
            {
                this.ScrollGrid(1);
                return;
            }
            else if (oldID >= 200 + TEXTURE_COL_CNT * (TEXTURE_ROW_CNT - 1))
            {
                this.ScrollGrid(-1);
                return;
            }
        }
        base.customSnapBehavior(direction, oldRegion, oldID);
    }

    public bool ScrollGrid(int direction)
    {
        bool scrolled = false;
        if (AtlasCurrIdx == -1)
        {
            if (direction > 0 && AtlasPicksDisplayIdx >= ATLAS_COL_CNT)
            {
                AtlasPicksDisplayIdx -= ATLAS_COL_CNT;
                scrolled = true;
            }
            else if (direction < 0 && AtlasPicksDisplayIdx < Math.Max(0, AtlasPicksDisplay.Count - AtlasPicks.Count))
            {
                AtlasPicksDisplayIdx += ATLAS_COL_CNT;
                scrolled = true;
            }
        }
        else
        {
            if (direction > 0 && TexturePicksDisplayIdx > 0)
            {
                TexturePicksDisplayIdx -= TEXTURE_COL_CNT;
                scrolled = true;
            }
            else if (
                direction < 0
                && TexturePicksDisplayIdx < Math.Max(0, TexturePicksDisplayCurr.Count - TexturePicks.Count)
            )
            {
                TexturePicksDisplayIdx += TEXTURE_COL_CNT;
                scrolled = true;
            }
        }
        if (scrolled)
        {
            Game1.playSound("shiny4");
        }
        return scrolled;
    }

    public override bool readyToClose()
    {
        return base.readyToClose() && AtlasCurrIdx < 0;
    }

    public override void snapToDefaultClickableComponent()
    {
        if (AtlasCurrIdx < 0)
        {
            currentlySnappedComponent = getComponentWithID(100);
        }
        else
        {
            currentlySnappedComponent = getComponentWithID(200);
        }
        snapCursorToCurrentSnappedComponent();
    }

    public override void populateClickableComponentList()
    {
        allClickableComponents ??= [];
        allClickableComponents.Clear();
        allClickableComponents.AddRange(AtlasPicks);
        allClickableComponents.AddRange(TexturePicks);
        allClickableComponents.Add(SubIconDisplay);
    }

    private void RecenterMenu()
    {
        Vector2 position = Utility.getTopLeftPositionForCenteringOnScreen(width, height, 0, 0);
        xPositionOnScreen = (int)position.X;
        yPositionOnScreen = (int)position.Y;

        foreach (RelativeCC ctc in AtlasPicks)
        {
            ctc.Reposition(xPositionOnScreen, yPositionOnScreen);
        }
        foreach (RelativeCC ctc in TexturePicks)
        {
            ctc.Reposition(xPositionOnScreen, yPositionOnScreen);
        }

        Mod_L.Reposition(xPositionOnScreen, yPositionOnScreen);
        Mod_R.Reposition(xPositionOnScreen, yPositionOnScreen);
        SubIconDisplay.Reposition(xPositionOnScreen, yPositionOnScreen);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        RecenterMenu();
    }

    private bool PopulateDisplayData()
    {
        ResetDisplayData();

        if (
            !(
                CurrentMod?.TryGetModRuleAtlas(
                    helper.GameContent,
                    out Dictionary<string, ItemSpriteRuleAtlas>? modRuleAtlas
                ) ?? false
            )
        )
        {
            return false;
        }
        foreach ((string key, ItemSpriteRuleAtlas ruleAtlas) in modRuleAtlas)
        {
            if (
                ItemRegistry.GetMetadata(ruleAtlas.QualifiedItemId)?.GetParsedData()
                is not ParsedItemData parsedItemData
            )
            {
                continue;
            }
            Rectangle baseSourceRect = parsedItemData.GetSourceRect();
            int displayIdx =
                ruleAtlas.ConfigIconSpriteIndex ?? ruleAtlas.Rules.SelectMany(rule => rule.SpriteIndexList).Min();
            List<DisplayInfo> textureDisplayList =
            [
                new(parsedItemData.ItemType.GetErrorTexture(), parsedItemData.ItemType.GetErrorSourceRect()),
            ];
            DisplayInfo? subIconDisplayInfo = null;
            if (
                ruleAtlas.SubIconScale > 0
                && ruleAtlas.TypeIdentifier == "(O)"
                && ruleAtlas.ConfigSubIconItemId != null
                && ItemRegistry.GetData(ruleAtlas.ConfigSubIconItemId) is ParsedItemData preserveData
            )
            {
                subIconDisplayInfo = new(preserveData.GetTexture(), preserveData.GetSourceRect())
                {
                    XOffset = ruleAtlas.SubIconOffset.X,
                    YOffset = ruleAtlas.SubIconOffset.Y,
                    Scale = 4 * ruleAtlas.SubIconScale,
                };
            }
            foreach (SourceTextureOption option in ruleAtlas.SourceTextureOptions)
            {
                Texture2D sourceTx = helper.GameContent.Load<Texture2D>(option.SourceTextureAsset);
                DisplayInfo iconDisplay = new(
                    sourceTx,
                    ItemSpriteComp.GetSourceRectForIndex(
                        sourceTx.ActualWidth,
                        displayIdx,
                        new(baseSourceRect.Width, baseSourceRect.Height)
                    )
                )
                {
                    PreserveIcon = subIconDisplayInfo,
                };
                textureDisplayList.Add(iconDisplay);
            }
            DisplayInfo? preserveDisplayAtlas = null;
            if (subIconDisplayInfo != null)
            {
                preserveDisplayAtlas = subIconDisplayInfo.ShallowClone();
                preserveDisplayAtlas.XOffset += PADDING + 64;
            }
            Texture2D currTx = helper.GameContent.Load<Texture2D>(ruleAtlas.ChosenSourceTexture.SourceTextureAsset);
            AtlasPickDisplayInfo atlasPickDisplay = new(
                parsedItemData.GetTexture(),
                parsedItemData.GetSourceRect(),
                TokenParser.ParseText(ruleAtlas.ConfigName) ?? parsedItemData.DisplayName,
                displayIdx,
                ruleAtlas,
                helper.GameContent,
                parsedItemData.ItemType.GetErrorTexture(),
                parsedItemData.ItemType.GetErrorSourceRect()
            )
            {
                PreserveIcon = preserveDisplayAtlas,
            };
            atlasPickDisplay.UpdateIconCurrent();
            AtlasPicksDisplay.Add(atlasPickDisplay);

            TexturePicksDisplayAll.Add(textureDisplayList);
        }
        return TexturePicksDisplayAll.Any();
    }

    private void ResetDisplayData()
    {
        AtlasCurrIdx = -1;
        AtlasPicksDisplayIdx = 0;
        TexturePicksDisplayIdx = 0;
        AtlasPicksDisplay.Clear();
        TexturePicksDisplayAll.Clear();
    }

    private void NextMod()
    {
        int i = CurrentModIdx + 1;
        if (i < 0 || i >= modDataHolders.Count)
            i = 0;
        while (i < modDataHolders.Count)
        {
            if (modDataHolders[i].HasDisplayData(helper.GameContent))
            {
                CurrentModIdx = i;
                Game1.playSound("shwip");
                return;
            }
            i++;
        }
        if (CurrentModIdx <= 0 || CurrentModIdx >= modDataHolders.Count - 1)
            return;
        i = 0;
        int prev = CurrentModIdx;
        while (i < prev)
        {
            if (modDataHolders[i].HasDisplayData(helper.GameContent))
            {
                CurrentModIdx = i;
                Game1.playSound("shwip");
                return;
            }
            i++;
        }
    }

    private void PrevMod()
    {
        int i = CurrentModIdx - 1;
        if (i < 0 || i >= modDataHolders.Count)
            i = modDataHolders.Count - 1;
        while (i >= 0)
        {
            if (modDataHolders[i].HasDisplayData(helper.GameContent))
            {
                CurrentModIdx = i;
                Game1.playSound("shwip");
                return;
            }
            i--;
        }
        if (CurrentModIdx <= 0 || CurrentModIdx >= modDataHolders.Count - 1)
            return;
        i = modDataHolders.Count - 1;
        int prev = CurrentModIdx;
        while (i >= prev)
        {
            if (modDataHolders[i].HasDisplayData(helper.GameContent))
            {
                CurrentModIdx = i;
                Game1.playSound("shwip");
                return;
            }
            i--;
        }
    }

    protected override void cleanupBeforeExit()
    {
        ResetDisplayData();
        config.SaveContentPackTextureOptions(modDataHolders);
        base.cleanupBeforeExit();
    }

    internal void Cleanup() => cleanupBeforeExit();

    private bool PreparePickUI()
    {
        if (CurrentMod == null)
        {
            foreach (ModProidedDataHolder holder in modDataHolders)
            {
                if (!holder.TryGetModRuleAtlas(helper.GameContent, out _))
                {
                    continue;
                }
            }
            NextMod();
        }

        PopulateDisplayData();
        RecenterMenu();
        if (Game1.options.snappyMenus && Game1.options.gamepadControls)
        {
            if (allClickableComponents == null)
                populateClickableComponentList();
            snapToDefaultClickableComponent();
        }
        return true;
    }

    private void ConsolePickUI(string arg1, string[] arg2)
    {
        if (PreparePickUI())
        {
            Game1.activeClickableMenu = this;
        }
    }

    internal void GMCMPickUI()
    {
        if (PreparePickUI())
        {
            if (Game1.activeClickableMenu is TitleMenu titleMenu)
            {
                titleMenu.SetChildMenu(this);
            }
            else
            {
                DelayedAction.functionAfterDelay(
                    () =>
                    {
                        if (Game1.activeClickableMenu == null)
                        {
                            Game1.activeClickableMenu = this;
                            return;
                        }
                        IClickableMenu menu = Game1.activeClickableMenu;
                        while (menu.GetChildMenu() != null)
                            menu = menu.GetChildMenu();
                        menu.GetParentMenu().SetChildMenu(null);
                        Game1.nextClickableMenu.Add(Game1.activeClickableMenu);
                        Game1.activeClickableMenu = this;
                    },
                    0
                );
            }
        }
    }
}
