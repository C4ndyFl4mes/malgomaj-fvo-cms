using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Server.API.Exceptions;
using Server.API.Routes.Internal.Image;
using Server.API.Routes.Internal.Image.InspectFile;
using Server.API.Routes.Internal.Image.Upload;
using Server.Enums;
using Server.Utils;

namespace Server.UI.Components.OriginalImageInspect;

public class OriginalImageInspectBase : ComponentBase, IDisposable
{
    private static readonly ImagePresetType[] EditableRasterPresets =
    [
        ImagePresetType.Banner,
        ImagePresetType.Square,
        ImagePresetType.Portrait,
        ImagePresetType.Landscape,
        ImagePresetType.Widescreen
    ];

    [Inject] protected InspectImageFileData InspectImageFileData { get; set; } = default!;
    [Inject] protected ImageUploadData ImageUploadData { get; set; } = default!;
    [Inject] protected ComponentExceptionHandler ComponentExceptionHandler { get; set; } = default!;
    [Inject] protected AuthenticationStateProvider AuthenticationStateProvider { get; set; } = default!;

    [Parameter, EditorRequired] public Guid ImageId { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback OnImageUpdated { get; set; }

    protected InspectFileModel? Image { get; set; }
    protected HashSet<ImagePresetType> SelectedPresets { get; set; } = [];
    protected bool IsLoading { get; set; }
    protected bool IsSaving { get; set; }
    protected string? ErrorMessage { get; set; }
    protected string? SuccessMessage { get; set; }
    protected string EditableFileName { get; set; } = string.Empty;
    protected string EditableAlt { get; set; } = string.Empty;
    protected bool IsEditingMetadata { get; set; }

    protected IReadOnlyList<ImagePresetType> RasterPresets => EditableRasterPresets;
    protected bool IsIconImage => Image?.IsIcon == true;
    private bool HasMetadataChanges => Image is not null &&
        (!string.Equals(EditableFileName, Image.FileName, StringComparison.Ordinal) ||
         !string.Equals(EditableAlt, Image.Alt, StringComparison.Ordinal));
    private bool HasPresetChanges => Image is not null &&
        !SelectedPresets.SetEquals(Image.ImagePresetsAndTheirFileSizes.Keys
            .Where(preset => preset != ImagePresetType.Thumbnail)
            .Where(preset => ImagePresets.All.ContainsKey(preset)));
    protected bool CanSave => !IsLoading && !IsSaving &&
        SelectedPresets.Count > 0 &&
        !string.IsNullOrWhiteSpace(EditableFileName) &&
        EditableFileName.Length <= 128 &&
        !string.IsNullOrWhiteSpace(EditableAlt) &&
        EditableAlt.Length <= 200 &&
        (HasMetadataChanges || (!IsIconImage && HasPresetChanges));

    private CancellationTokenSource? _cts;
    private Guid? _loadedImageId;

    protected override Task OnParametersSetAsync()
    {
        return _loadedImageId == ImageId ? Task.CompletedTask : LoadImageAsync();
    }

    protected Task SetPresetAsync(ImagePresetType preset, ChangeEventArgs args)
    {
        if (IsIconImage || preset == ImagePresetType.Thumbnail || !ImagePresets.All.ContainsKey(preset))
            return Task.CompletedTask;

        if (args.Value is true)
            SelectedPresets.Add(preset);
        else
            SelectedPresets.Remove(preset);

        SuccessMessage = null;
        return Task.CompletedTask;
    }

    protected void StartMetadataEditing()
    {
        IsEditingMetadata = true;
        ErrorMessage = null;
        SuccessMessage = null;
    }

    protected void CancelMetadataEditing()
    {
        if (Image is not null)
        {
            EditableFileName = Image.FileName;
            EditableAlt = Image.Alt;
        }

        IsEditingMetadata = false;
        ErrorMessage = null;
    }

    protected string PresetName(ImagePresetType preset) => preset switch
    {
        ImagePresetType.Banner => "Banderoll",
        ImagePresetType.Square => "Kvadrat",
        ImagePresetType.Portrait => "Porträtt",
        ImagePresetType.Landscape => "Liggande",
        ImagePresetType.Widescreen => "Bredbild",
        ImagePresetType.Thumbnail => "Miniatyr",
        ImagePresetType.Icon => "Ikon",
        _ => preset.ToString()
    };

    protected async Task SaveChangesAsync()
    {
        if (Image is null || !CanSave)
            return;

        IsSaving = true;
        ErrorMessage = null;
        SuccessMessage = null;

        CancellationTokenSource nextCts = new();
        CancellationTokenSource? previousCts = Interlocked.Exchange(ref _cts, nextCts);
        previousCts?.Cancel();
        previousCts?.Dispose();

        try
        {
            AuthenticationState state = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            UploadImageRequest request = new()
            {
                ImageId = Image.ImageId.ToString(),
                FileName = EditableFileName,
                Alt = EditableAlt,
                PresetsToGenerate = SelectedPresets.Select(preset => preset.ToString()).ToArray()
            };

            ComponentResult<bool> result = await ComponentExceptionHandler.RunAsync(async () =>
            {
                await ImageUploadData.UploadImageAsync(state.User, request, nextCts.Token);
                return true;
            });

            if (nextCts.IsCancellationRequested || result.IsCanceled)
                return;

            if (!result.IsSuccess)
            {
                ErrorMessage = result.Error?.Message ?? result.ValidationError?.Message ??
                    "Ett oväntat fel inträffade när bildändringarna skulle sparas.";
                return;
            }

            await OnImageUpdated.InvokeAsync();
            await LoadImageAsync();
            if (ErrorMessage is not null)
                return;

            IsEditingMetadata = false;
            SuccessMessage = "Bildändringarna har sparats.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task LoadImageAsync()
    {
        CancellationTokenSource nextCts = new();
        CancellationTokenSource? previousCts = Interlocked.Exchange(ref _cts, nextCts);
        previousCts?.Cancel();
        previousCts?.Dispose();

        IsLoading = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            AuthenticationState state = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            ComponentResult<InspectFileModel> result = await ComponentExceptionHandler.RunAsync(
                () => InspectImageFileData.InspectFileAsync(state.User, ImageId, nextCts.Token));

            if (nextCts.IsCancellationRequested || result.IsCanceled)
                return;

            if (result.IsSuccess && result.Value is not null)
            {
                Image = result.Value;
                _loadedImageId = ImageId;
                EditableFileName = result.Value.FileName;
                EditableAlt = result.Value.Alt;
                IsEditingMetadata = false;
                SelectedPresets = result.Value.ImagePresetsAndTheirFileSizes.Keys
                    .Where(preset => preset != ImagePresetType.Thumbnail)
                    .Where(preset => ImagePresets.All.ContainsKey(preset))
                    .ToHashSet();
                return;
            }

            ErrorMessage = result.Error?.Message ?? result.ValidationError?.Message ??
                "Ett oväntat fel inträffade när bilden skulle hämtas.";
        }
        finally
        {
            if (ReferenceEquals(Volatile.Read(ref _cts), nextCts))
                IsLoading = false;
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _cts, null);
        cts?.Cancel();
        cts?.Dispose();
    }
}
