using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

// Port of src/ui/ItemPhotos.ts

public static class ItemPhotos
{
    private const int SIZE = 168;

    /// <summary>
    /// Takes a little photograph of each find, for the polaroids on the Lost & Found board, into `photos`. It uses a renderer
    /// of its own, once, while the game loads, and may stop for a frame after each photo (LoadSlice), so the loading screen
    /// keeps moving. If the photos cannot be taken the map is simply left short: the board reads fine without pictures.
    /// </summary>
    public static IEnumerator takeItemPhotos(IEnumerable<string> ids, Dictionary<string, UnityEngine.Texture> photos)
    {
        var shoot = new Shoot();
        if (!shoot.Ready()) yield break;
        foreach (var id in ids.Distinct())
        {
            if (!shoot.Photo(id, photos)) break;
            yield return LoadSlice.MayPause;
        }
        shoot.Done();
    }

    /// <summary>The photographer: its renderer, scene, light and camera, and one photo at a time.</summary>
    private class Shoot
    {
        private NativeRender.GameRenderer renderer;
        private THREE.Scene scene;
        private THREE.PerspectiveCamera camera;
        private readonly THREE.Box3 box = new THREE.Box3();
        private readonly THREE.Vector3 middle = new THREE.Vector3(), size = new THREE.Vector3();

        public bool Ready()
        {
            try
            {
                renderer = new NativeRender.GameRenderer(onScreen: false);
                renderer.setSize(SIZE, SIZE, false);
                renderer.toneMapping = NativeRender.ToneMapping.ACESFilmicToneMapping;
                scene = new THREE.Scene { name = "Item photos" };
                scene.background = new THREE.Color(0xd9c6a3);
                var sun = new THREE.DirectionalLight(0xfff2dc, 3);
                sun.position.set(2, 4, 3);
                scene.add(new THREE.HemisphereLight(0xffffff, 0xb59a70, 1.6), sun);
                camera = new THREE.PerspectiveCamera(28, 1, 0.01, 100);
                return true;
            }
            catch (Exception e)
            {
                Skipped(e);
                return false;
            }
        }

        public bool Photo(string id, Dictionary<string, UnityEngine.Texture> photos)
        {
            try
            {
                var item = LootGenerator.buildItem(id);
                scene.add(item);
                box.setFromObject(item).getCenter(middle);
                double reach = box.getSize(size).length() / 2;
                // from a little above, the way you would photograph something on a table, and close enough to fill the frame
                camera.position.copy(middle).add(new THREE.Vector3(0.45, 0.8, 0.95).normalize().multiplyScalar(reach / Math.Sin(THREE.MathUtils.degToRad(14)) * 1.02));
                camera.lookAt(middle);
                renderer.render(scene, camera);
                photos[id] = renderer.Snapshot();
                scene.remove(item);
                item.traverse(o => { if (o is THREE.Mesh m) m.geometry.dispose(); });
                return true;
            }
            catch (Exception e)
            {
                Skipped(e);
                Done();
                return false;
            }
        }

        public void Done()
        {
            renderer?.dispose();
            renderer = null;
        }

        private static void Skipped(Exception e) => UnityEngine.Debug.LogWarning("Item photos skipped: " + e.Message);
    }
}
