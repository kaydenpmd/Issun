"""Fetches the demo's songs from Apple's catalog into a song list that DemoSongs reads: songs.json, and each song's cover in covers/.

Usage: python3 tools/demo_songs.py FOLDER [CATALOG_ID...]

The songs are the demo's own (src/Issun.Core/Demo/DemoHost.cs), real songs the owner offered for Issun's and Ammy's pictures on Dec 16, 2026, and the demo gives each one the cover of the list's song with its catalog ID. Covers are fetched as a run starts and never committed, because this repository is public. The Windows sandbox (tools/sandbox/run.ps1) runs it, and so do the Linux desktop tests, in the desktops job of .github/workflows/linux.yml. The Mac app draws no cover, so the Mac job doesn't. It exits 1 when it fetched no song.

A CATALOG_ID adds that song to the list. It isn't one of the demo's own, so the demo plays it in place of its first song (DemoSongs). linux.yml gives GNOME's and KDE's pictures their songs this way.
"""
import json
import os
import sys
import urllib.request

# The catalog IDs of the demo's songs that have one: "Some Years" by GABUISLOST, "i" by Kendrick Lamar, "Don't Chart" by Cardi B and "Ubiquitous" by r-906, Mirin Sheeno, Hatsune Miku & Aoide. DemoHost.cs lists the same songs, so change a song in both places.
CATALOG_IDS = ["6785932399", "1444846349", "6812477308", "6844090503"]


def fetch(catalog_id, covers):
    """The song's songs.json entry, with its 600-pixel cover saved in covers as <catalog ID>.jpg."""
    with urllib.request.urlopen(f"https://itunes.apple.com/lookup?id={catalog_id}&country=us", timeout=30) as response:
        song = json.load(response)["results"][0]
    cover = catalog_id + ".jpg"
    urllib.request.urlretrieve(song["artworkUrl100"].replace("100x100bb", "600x600bb"), os.path.join(covers, cover))
    return {"title": song["trackName"], "artist": song["artistName"], "album": song["collectionName"],
            "duration": song["trackTimeMillis"] / 1000, "storeId": catalog_id,
            "explicit": song.get("trackExplicitness") == "explicit", "cover": cover}


def main(folder, more):
    covers = os.path.join(folder, "covers")
    os.makedirs(covers, exist_ok=True)
    songs = []
    catalog_ids = CATALOG_IDS + more
    for catalog_id in catalog_ids:
        try:
            entry = fetch(catalog_id, covers)
        except (OSError, ValueError, KeyError, IndexError) as error:
            print(f"couldn't fetch {catalog_id}: {error}")
            continue
        songs.append(entry)
        print(json.dumps(entry, ensure_ascii=False))
    with open(os.path.join(folder, "songs.json"), "w", encoding="utf-8") as out:
        json.dump(songs, out, ensure_ascii=False, indent=1)
    print(f"{len(songs)} of {len(catalog_ids)} songs in {folder}")
    return 0 if songs else 1


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    sys.exit(main(sys.argv[1], sys.argv[2:]))
