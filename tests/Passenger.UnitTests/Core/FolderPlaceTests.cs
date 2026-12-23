using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A folder found again where it is once it, or one above it, was renamed: by what it is, never by its name.</summary>
public sealed class FolderPlaceTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("folder-place-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_folder_renamed_is_found_beside_where_it_stood_and_one_below_it_with_it()
    {
        string folder = Made("shop/src/app");
        Made("beside/src/app");
        FolderPlace itself = FolderPlace.Of(Path.Combine(root, "shop"));
        FolderPlace below = FolderPlace.Of(folder);
        Assert.Null(below.Renamed());
        Directory.Move(Path.Combine(root, "shop"), Path.Combine(root, "store"));
        Assert.Equal(Path.Combine(root, "store"), itself.Renamed());
        Assert.Equal(Path.Combine(root, "store", "src", "app"), below.Renamed());
    }

    [Fact]
    public void One_deleted_or_moved_to_another_folder_is_not_found_though_another_was_made_beside_it()
    {
        string folder = Made("shop");
        FolderPlace place = FolderPlace.Of(folder);
        Directory.Delete(folder);
        Made("shop2");
        Assert.Null(place.Renamed());
        Made("shop");
        Assert.Null(place.Renamed());

        FolderPlace moved = FolderPlace.Of(Made("till"));
        Directory.Move(Path.Combine(root, "till"), Path.Combine(Made("elsewhere"), "till"));
        Assert.Null(moved.Renamed());
    }

    [Fact]
    public void One_moved_anywhere_is_found_among_the_places_its_top_may_be()
    {
        string folder = Made("shop/src");
        string other = Made("prices");
        FolderPlace place = FolderPlace.Of(folder);
        string top = Path.Combine(root, "shop");
        Assert.Null(place.AmongTops(top, [top, other]));
        string now = Path.Combine(Made("elsewhere"), "orders");
        Directory.Move(top, now);
        Assert.Equal(Path.Combine(now, "src"), place.AmongTops(top, [other, now]));
        Assert.Null(place.AmongTops(top, [other]));
    }

    private string Made(string relative) => Directory.CreateDirectory(Path.Combine(root, relative)).FullName;
}
