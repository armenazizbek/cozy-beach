using System;
using VisualElement = UnityEngine.UIElements.VisualElement;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using static Achievements;
using static Beach;
using static ItemPhotos;
using static Items;
using static Journal;
using static Mail;
using static MapView;
using static Rain;
using static Sandcastles;
using static SaveGame;
using static SeaCave;
using static SeaTreasure;
using static Settings;
using static StateManager;
using static Story;
using static Underground;
using static Underwater;

// Game: photos. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- photos

    /// <summary>Asks for a photo of the next frame (see <see cref="capturePhoto"/>).</summary>
    private void takePhoto()
    {
        double now = JS.Now();
        if (now - lastPhoto < 700 || photoPending) return;
        if (state.photos.Count >= Photos.MAX_PHOTOS)
        {
            audio.error();
            ui.toast(Loc.T("toast.album_full"));
            return;
        }
        lastPhoto = now;
        photoPending = true;
    }

    /// <summary>Takes the photo: this frame's view of the world, without the hands or the page on top.</summary>
    private void capturePhoto()
    {
        photoPending = false;
        if (!(camView && holdingCamera && gameState == "EXPLORE")) return;
        // the caption is written now, as the shutter goes; the picture arrives from the GPU a frame or two later
        string caption = photoCaption();
        // a fine sandcastle in the picture at sunset is what Busker Bo asked for (CastleWishes)
        bool sunset = !diving && !underground && rain.amount <= 0.4 && dayTime >= 0.5 && dayTime < 0.64;
        void developed(UnityEngine.Texture2D tex)
        {
            string id = tex != null ? Photos.save(tex) : null;
            if (id == null)
            {
                audio.error();
                ui.toast(Loc.T("toast.camera_jammed"));
                return;
            }
            audio.shutter();
            ui.photoFlash();
            dog.photographed();
            state.addPhoto(id, caption);
            discover("photo_first");
            checkPhotoWish(sunset);
        }
        // underwater the page lays a soft blue over the whole view; the photo gets the same, so it shows what the diver saw
        if (diving) renderer.CapturePhoto(camera, developed, 900, new UnityEngine.Color32(15, 85, 125, 255), 0.24f);
        else renderer.CapturePhoto(camera, developed);
    }

    /// <summary>Written under each photo: the day, the time of day and where it was taken.</summary>
    private string photoCaption()
    {
        double t = dayTime;
        string when = rain.amount > 0.4 ? Loc.T("photo.when.rain")
            : t < 0.08 || t > 0.94 ? Loc.T("photo.when.dawn")
            : t < 0.2 ? Loc.T("photo.when.morning")
            : t < 0.42 ? Loc.T("photo.when.midday")
            : t < 0.5 ? Loc.T("photo.when.afternoon")
            : t < 0.64 ? Loc.T("photo.when.sunset")
            : Loc.T("photo.when.night");
        if (underground) return Loc.F("photo.caption_underground", state.data.day);
        string where = diving ? Loc.T("photo.where.underwater")
            : onIsland ? (islandAt(player.x, player.z).kind == 1 ? Loc.T("photo.where.lagoon") : islandAt(player.x, player.z).kind == 2 ? Loc.T("photo.where.ember") : Loc.T("photo.where.island"))
            : vehicle == "boat" ? Loc.T("photo.where.sea")
            : JS.Hypot(player.x, player.z - CAMP_Z) < 16 ? Loc.T("photo.where.camp")
            : Loc.T("photo.where.beach");
        return Loc.F("photo.caption", state.data.day, when, where);
    }

    /// <summary>Puts the pinned photos on the camp's photo board, oldest first, when they have changed.</summary>
    private void refreshPhotoBoard()
    {
        var pinned = state.photos.Where(p => p.pinned).Take(Photos.BOARD_SLOTS).ToList();
        var key = string.Join(",", pinned.Select(p => p.id));
        if (key == boardKey) return;
        boardKey = key;
        camp.setPhotos(pinned.Select(p => (UnityEngine.Texture)Photos.get(p.id)).Where(t => t != null).ToList());
    }
}
