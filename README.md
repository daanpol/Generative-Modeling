# Generative Modeling

Explore computational geometry with [PicoGK](https://picogk.org/). Inspect a heat exchanger with an eight-port rotary valve, explore a six-layer turbine cutaway, or turn the space inside an air manifold into a hollow solid.

![Browser view of the turbine cutaway, with the upper lattice, central body, curved vanes and lower tube bank visible](docs/cutaway.png)

## Start here

Open [wwwroot/index.html](wwwroot/index.html) locally to try the diagrams and compare seven precomputed manifolds. The guide works offline. The 3D viewers use a local .NET server.

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and use a WebGL 2 browser. Tested on Windows x64. From the repository root, generate the grids for the models you want to inspect and start the server. You can skip either pair of generation commands.

```sh
dotnet restore --locked-mode
dotnet run -c Release -- exchanger 0.4
dotnet run -c Release -- exchanger 0.2
dotnet run -c Release -- cutaway 0.32
dotnet run -c Release -- cutaway 0.1
dotnet run -c Release
```

| Page on your machine | What to try |
| --- | --- |
| [Visual guide](http://127.0.0.1:5188/) | Step through a cross-section, change voxel spacing, then compare the volume of seven parts. |
| [Heat exchanger](http://127.0.0.1:5188/exchanger.html) | Choose **Coolant paths** and switch between **Exchange** and **Bypass**. |
| [Turbine inspector](http://127.0.0.1:5188/inspect.html) | Choose **Front**, switch to **Layer colours**, or use **Solo** to isolate the lattice. |
| [Manifold studio](http://127.0.0.1:5188/studio.html) | Adjust six parameters and export the selected view as binary STL in millimetres. |

The server listens on the loopback interface. Stop it with Ctrl+C. Generated grids live in `wwwroot/geometry/`. They stay on the local machine and can be rebuilt from source.

## Heat exchanger with an eight-port valve

![PicoGK heat exchanger with a four-slot rotor at left and twelve interleaved coolant gaps at right](docs/exchanger.png)

Tesla uses an eight-port valve to route coolant and a separate chiller for heat exchange. See [Tesla’s service overview](https://service.tesla.com/docs/Public/ServiceMode/service_mode_user_guide.pdf#page=43) and [E-Mobility Engineering’s teardown](https://www.emobility-engineering.com/tesla-octovalve/). [Exchanger.cs](Exchanger.cs) is an original two-position liquid-to-liquid concept. The dimensions, port map and switch positions are specific to this model.

Four hose tails feed the left half of the valve seat. Four headers connect the right half to a corrugated plate stack. In **Exchange**, the slots bridge left to right. The warm liquid (orange) and cool liquid (blue) each occupy six alternating gaps. Each gap opens to its own two headers and has metal rings around the other pair. In **Bypass**, the rotor turns 90° and connects each pair of hoses directly. Grey passages are isolated from the hoses. The arrows show the intended flow directions at the two end positions.

Use **Cutaway** to lift the covers and open a window in the stack. **Assembled** restores the covers. Use **Solo** to isolate a circuit, or drag **Section height** down to expose the ports underneath the rotor. The camera uses a 0.40 mm grid while moving and the 0.20 mm grid at rest. For the lighter grid alone, generate just 0.4 and [open the preview](http://127.0.0.1:5188/exchanger.html?grid=0.4).

PicoGK subtracts the two coolant volumes from the solid geometry and checks them for overlap. The display fills are inset by 0.12 mm to keep coincident faces from flickering. The viewer illustrates routing. Leakage, seals, switching transients, pressure drop and heat transfer have not been simulated or validated for manufacture.

### Optional 3D files

```sh
dotnet run -c Release -- exchanger 0.2 vdb
python tools/export_exchanger.py 0.4
```

The first command also saves eight OpenVDB layers to `out/exchanger/0.2/`. The second uses NumPy and the previously generated 0.40 mm grid to write `out/exchanger/0.4/heat-exchanger.glb`. This static cutaway contains six named meshes in the exchange position. Use `0.2` for the larger GLB.

## Turbine cutaway

[Cutaway.cs](Cutaway.cs) reconstructs the appearance of an upright sectioned object from one photograph. The approximate 120 mm casing diameter and 164 mm height establish a modelling scale. Interior shapes, blade counts and hidden surfaces are visual interpretations. The layers can overlap at their interfaces. This is a static display model with no working internals, performance model or manufacturing validation.

The central body comes from revolving a profile. Separate swept surfaces form the curved vanes. Boolean cuts open the casing and reveal the concentric liners, crossed lattice and tube bank. PicoGK samples each layer as a signed-distance field. [Bake.cs](Bake.cs) extracts indexed triangles and computes smooth normals before splitting large meshes for transfer to WebGL.

- Drag to orbit, right-drag or Shift-drag to pan, and scroll to zoom at the cursor. Double-click to reset the camera.
- Use the layer checkboxes for visibility and **Solo** to isolate one layer. **All** brings the assembly back.
- Move the section slider to clip away geometry above a chosen height. This is a viewer clipping plane, so it leaves an open edge.
- Use **Explode layers** to separate the parts. **Snapshot** saves a transparent PNG of the viewport.

### Optional high-resolution volume data

After generating the two regular grids, run this command on a high-memory workstation.

```sh
dotnet run -c Release -- cutaway 0.036 fine
```

It creates six OpenVDB files in `out/0.036/` and a set of smaller browser buffers in `wwwroot/geometry/0.036/`. Allow tens of gigabytes of free disk space and several minutes for generation. Select **0.036 mm** in the inspector or open [the fine view](http://127.0.0.1:5188/inspect.html?grid=0.036). If a layer is still being generated, the viewer uses its 0.10 mm version until the fine data is available. To regenerate a single layer, append its name, for example `cutaway 0.036 fine weave`.

| Grid spacing | Use | Approximate cost |
| --- | --- | --- |
| 0.32 mm | Navigation | 7.3 million triangles |
| 0.10 mm | Default inspection | 78 million triangles |
| 0.036 mm | Close inspection and VDB export | 605,168,956 triangles in about 11.30 GiB of mesh buffers |

Mesh buffer size measures vertex and index data. GPU drivers, browser processes and framebuffers require additional memory. A voxel count alone cannot predict peak memory because PicoGK stores a sparse field around surfaces. Choose a coarser spacing if the device struggles. The browser uses the 0.32 mm mesh while moving.

## Air manifold

![Three rendered variants of the manifold](docs/manifolds.png)

[Manifold.cs](Manifold.cs) builds air passages from overlapping beams. An outward offset creates the envelope. The model adds the collars and mounting flange, cuts the bolt holes, and subtracts the original air passages. Change the number of outlets and their diameters follow the rule `inlet diameter / sqrt(outlets)`. Equal combined opening area does not guarantee equal flow.

```sh
dotnet run -c Release -- export
dotnet run -c Release -- export swirl
dotnet run -c Release -- sweep swirl
```

The first command writes three STLs to `out/`. The second generates only the five-outlet version. The last prints a CSV comparison for two through eight outlets with the other inputs held fixed. The studio previews at 0.6 mm and generates exports at 0.3 mm. The optional [Blender script](tools/render.py) renders the three exported meshes.

## Verification

The optional checks require Python, NumPy and SciPy. Run them after generating the corresponding files.

```sh
python tools/check.py out/fork.stl out/swirl.stl out/crown.stl
python tools/check.py wwwroot/geometry/exchanger/0.4 wwwroot/geometry/exchanger/0.2
python tools/check.py wwwroot/geometry/0.32 wwwroot/geometry/0.1 wwwroot/geometry/0.036
```

The STL check tests connectivity, winding, paired edges, nonzero triangle area and positive signed volume. The browser data check reads the manifests, checks chunk lengths and vertex coordinates, and confirms that indices stay within their vertex buffers.

The exchanger checks also count connected components, test paired edges and sample the valve seat to verify which ports share a slot at each end position.

## Background

- Lin Kayser and LEAP 71, [PicoGK 2.4.1](https://github.com/leap71/PicoGK), [DOI 10.5281/zenodo.25234023](https://doi.org/10.5281/zenodo.25234023). The geometry kernel is distributed under Apache 2.0.
- [All you need is a few functions](https://jlk.ae/2023/10/16/fundamentals-of-computational-engineering-part-5-all-you-need-is-a-few-functions/) explains the geometric operations.
- [RISC in PicoGK](https://jlk.ae/2023/12/06/the-power-of-reduced-instruction-sets/) explains why the design rules live in the program that calls the kernel.
