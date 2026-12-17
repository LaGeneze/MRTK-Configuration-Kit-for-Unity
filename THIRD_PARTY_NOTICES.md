# Third-party notices

The kit's own code (everything outside `Payload~/`) is MIT licensed, see [LICENSE](LICENSE).

`Payload~/` contains unmodified copies of the packages the kit installs into a project. Each keeps its own license; the license
texts are in [ThirdPartyLicenses/](ThirdPartyLicenses). Their integrity can be checked against
[Payload~/SHA256SUMS.txt](Payload~/SHA256SUMS.txt).

| Package | Version | License | Source |
| --- | --- | --- | --- |
| Mixed Reality Toolkit 3 (`org.mixedrealitytoolkit.*`: core, input, spatialmanipulation, uxcore, uxcomponents, standardassets, windowsspeech) | 4.0.0-pre.x (assets 3.3.0-pre.1) | BSD 3-Clause | https://github.com/MixedRealityToolkit/MixedRealityToolkit-Unity |
| Mixed Reality OpenXR plugin (`com.microsoft.mixedreality.openxr`) | 1.11.2 | MIT | https://github.com/microsoft/MixedReality-OpenXR-Unity |
| MRTK Graphics Tools (`com.microsoft.mrtk.graphicstools.unity`) | as shipped | MIT | https://github.com/microsoft/MixedReality-GraphicsTools-Unity |
| MRTK Windows TTS (`com.microsoft.mrtk.tts.windows`) | as shipped | MIT | see its LICENSE in ThirdPartyLicenses |
| Microsoft Spatializer (`com.microsoft.spatialaudio.spatializer.unity`) | 2.0.55 | MIT (as declared in its package.json) | https://github.com/microsoft/spatialaudio-unity |
| HoloDemo Interaction / Simulator / Environment (`com.holodemo.*`) | 0.1.0 | MIT (same as this kit) | this repository |

Unity packages (Input System, URP, AR Foundation, XR Interaction Toolkit, XR Hands, XR Management, OpenXR plugin) are **not**
shipped here: the kit asks the Unity Package Manager for them, under Unity's own terms.

This project is independent. It is not affiliated with, endorsed by or supported by Microsoft or Unity Technologies.
"HoloLens", "Microsoft" and "Unity" are trademarks of their owners.
