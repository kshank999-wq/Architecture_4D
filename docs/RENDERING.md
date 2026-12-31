# Rendering

Architecture 4D makes photoreal images by handing the model to a path-tracing renderer instead of
writing its own.

## Built in: Blender Cycles (free)

**Render** on the ribbon, or `a4d render`, does the following:

1. Builds a scene from the model: meshes by material, PBR materials, light fixtures and cameras.
2. Writes it to a temporary `.glb` file.
3. Writes a small Python script and runs Blender headless:
   `blender -b --factory-startup -P script.py`.
4. The script does the following:
   - imports the glTF;
   - sets the camera;
   - adds a Nishita physical sky and a sun from the site's latitude and longitude, the date and the
     time (`SunPosition`, NOAA formulas; a test checks it at the solstice);
   - turns on Cycles on the GPU when one is found (OptiX, CUDA, HIP, Metal or oneAPI), otherwise the CPU;
   - applies denoising, the AgX view transform (Filmic on older versions) and exposure;
   - renders a PNG.

Install Blender 4.x. The program looks for it in this order:

1. the `A4D_BLENDER` environment variable;
2. `PATH`;
3. `Program Files\Blender Foundation\Blender 4.x`;
4. `/Applications/Blender.app` on macOS.

You can also give the path in the Render window or with `--blender`.

```
a4d render house.a4d house.png --samples 256 --size 2560x1440 --camera "Exterior SW"
```

> Status: the scene export and the script are tested. A full Cycles render has not run in CI yet,
> because CI does not install Blender.

## What carries over to the renderer

| Model | glTF | Cycles |
|---|---|---|
| Material colour, roughness, metallic | `pbrMetallicRoughness` | Principled BSDF |
| Glass (transmission, IOR) | `KHR_materials_transmission`, `KHR_materials_ior` | Principled transmission |
| Light lenses (emissive) | `emissiveFactor` | Emission |
| Textures and tile sizes | embedded images, UVs in tile units | Image texture |
| Light fixtures: lumens, colour temperature, beam angle | `KHR_lights_punctual` (candela, colour from kelvin) | Point and spot lights |
| Cameras | glTF cameras | Scene cameras |
| BIM data (id, category, type, quantities) | node `extras` | Custom properties |

## Other renderers

The same `.glb` (from **Export → glTF**, or **Render → Export glTF for another renderer**) opens in
Twinmotion, Unreal Engine, D5 Render, Enscape's importer, KeyShot, Omniverse and three.js. Element
ids travel in the node extras, so a renderer scene can be linked back to the model.

Direct bridges are a later step: live links that update the renderer when the model changes,
starting with Twinmotion/Unreal Datasmith and Omniverse USD.
