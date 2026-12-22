# Third-party notices

## Included in MixMic

### Google Sans Flex (watch)

The watch uses digit outlines derived from [Google Sans Flex](https://github.com/google/fonts/tree/main/ofl/googlesansflex), including its roundness axis. Copyright 2025 The Google Sans Flex Project Authors. The SIL Open Font License 1.1 is included in assets/fonts/GoogleSansFlex-OFL.txt and embedded as Material.GoogleSansFlex-OFL.txt.

### Roboto Flex (typography)

MixMic Flex Text and MixMic Flex Display are static subsets of [Roboto Flex](https://github.com/google/fonts/tree/main/ofl/robotoflex).
The native watch embeds MixMic clock outlines (Material.Clock.bin) derived from the same OFL-licensed family. The data contains numerals and the colon sampled at five positions along the weight, width and optical size axes.
The Smart Glance web preview embeds the variable Latin subset from [Google Fonts](https://fonts.google.com/specimen/Roboto+Flex), using the weight, width and optical size axes. The same OFL is included in the offline HTML.
Copyright 2017 The Roboto Flex Project Authors. The fonts are licensed under the SIL Open Font License 1.1, included in [assets/fonts/OFL.txt](assets/fonts/OFL.txt) and embedded as `Material.OFL.txt` in the executable.

### FastEnhancer (noise suppression model)

`model/fastenhancer_b_spec.onnx` is the FastEnhancer Base 48 kHz model, unmodified, from
https://github.com/aask1357/fastenhancer (release "ONNX models v1 (48kHz)").

```
MIT License

Copyright (c) 2025 AHN Sung Hwan

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Used but not included

MixMic loads these from your PC when they are present. They are not part of the MixMic download.

- **ONNX Runtime**: the copy built into Windows 11 (`System32\onnxruntime.dll`), used for noise suppression.
- **OpenVR** (`openvr_api.dll`): the copy installed with SteamVR, used for the dashboard panel.
- **VB-Cable** by VB-Audio: optional, installed separately by the user.
- **Steam Streaming Microphone**: virtual audio device installed with Steam.

## Trademarks

VRChat, SteamVR, Steam, Steam Link, Spotify, Meta Quest and VB-Cable are trademarks of their respective owners.
MixMic is an independent project and is not affiliated with, endorsed by or sponsored by any of them.
