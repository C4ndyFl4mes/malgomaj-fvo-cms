using Microsoft.AspNetCore.Components;
// using Server.API.Routes.ImageFile.POST;
using Server.UI.Layout;
// using Server.API.Enums;
using Microsoft.AspNetCore.Components.Forms;
using FluentValidation;
using FluentValidation.Results;
using Server.API.Exceptions;
using Server.UI.States;
using Server.UI.Components.OriginalImagesList;
// using Server.API.Routes.ImageFile.GET;
// using Server.UI.Components.ImageTabs;
// using Server.UI.Components;

namespace Server.UI.Pages.Files.ImagesPage;

public class ImagesBase : ComponentBase
{
    [Inject]
    protected NavigationState NavigationState { get; set; } = default!;

    protected Guid? SelectedImageId { get; set; }
    protected OriginalImagesListBase? ImagesListRef { get; set; }

    protected override void OnInitialized()
    {
        NavigationState.SetBreadcrumbs([
            new BreadcrumbModel
            {
                Title = "Panel",
                Href = "/admin/panel"
            },
            new BreadcrumbModel
            {
                Title = "Filer"
            },
            new BreadcrumbModel
            {
                Title = "Bildhantering",
                Href = "/admin/files/images"
            }
        ]);
    }

    protected Task SelectImageAsync(Guid imageId)
    {
        SelectedImageId = imageId;
        return Task.CompletedTask;
    }

    protected Task CloseInspectionAsync()
    {
        SelectedImageId = null;
        return Task.CompletedTask;
    }

    protected Task RefreshImagesAsync() =>
        ImagesListRef?.RefreshAsync() ?? Task.CompletedTask;
}