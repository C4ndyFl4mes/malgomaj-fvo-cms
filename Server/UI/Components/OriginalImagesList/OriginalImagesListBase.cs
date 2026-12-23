using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Server.API.Exceptions;
using Server.API.Routes.Internal.Image;
using Server.API.Routes.Internal.Image.ListFiles;

namespace Server.UI.Components.OriginalImagesList;

public class OriginalImagesListBase : ComponentBase, IDisposable
{
    [Inject] protected ListImageFilesData ListImageFilesData { get; set; } = default!;
    [Inject] protected ComponentExceptionHandler ComponentExceptionHandler { get; set; } = default!;
    [Inject] protected AuthenticationStateProvider AuthenticationStateProvider { get; set; } = default!;

    [Parameter] public EventCallback<Guid> OnImageSelected { get; set; }
    [Parameter] public Guid? SelectedImageId { get; set; }

    protected ListFilesResponse? Response { get; set; }
    protected bool IsLoading { get; set; }
    protected string? ErrorMessage { get; set; }

    private CancellationTokenSource? _cts;

    protected override Task OnInitializedAsync() => LoadPageAsync(1);

    public Task RefreshAsync() => LoadPageAsync(Response?.Pagination.PageNumber ?? 1);

    protected Task PreviousPageAsync() => LoadPageAsync(Math.Max(1, (Response?.Pagination.PageNumber ?? 1) - 1));

    protected Task NextPageAsync()
    {
        Pagination? pagination = Response?.Pagination;
        return pagination?.HasNextPage == true
            ? LoadPageAsync(pagination.PageNumber + 1)
            : Task.CompletedTask;
    }

    protected Task SelectImageAsync(Guid imageId) => OnImageSelected.InvokeAsync(imageId);

    private async Task LoadPageAsync(int pageNumber)
    {
        CancellationTokenSource nextCts = new();
        CancellationTokenSource? previousCts = Interlocked.Exchange(ref _cts, nextCts);
        previousCts?.Cancel();
        previousCts?.Dispose();

        IsLoading = true;
        ErrorMessage = null;
        try
        {
            AuthenticationState state = await AuthenticationStateProvider.GetAuthenticationStateAsync();
            ComponentResult<ListFilesResponse> result = await ComponentExceptionHandler.RunAsync(
                () => ListImageFilesData.ListFilesAsync(state.User, pageNumber, nextCts.Token));

            if (nextCts.IsCancellationRequested || result.IsCanceled)
                return;

            if (result.IsSuccess && result.Value is not null)
            {
                Response = result.Value;
                return;
            }

            ErrorMessage = result.Error?.Message ?? result.ValidationError?.Message ??
                "Ett oväntat fel inträffade när bilderna skulle hämtas.";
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
