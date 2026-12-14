# `video/1`

Header `native/include/is2l_video.h`; SDK `IVideoTap` (needs `video.tap`). Each core fills per-screen buffers,
optional depth or a second eye, and layout hints. Caps bits `IS2L_VIDEO_MONO|STEREO|DEPTH|COMPOSITE`.

| core | export | 1.0.6 |
|---|---|---|
| Azahar | `azahar_video_caps`, `azahar_video_read` (eye 0/1) | stereo |
| Eden | `eden_video_caps`, `eden_video_depth` | depth export |
| melonDS | `mds_video_caps` | mono + existing 3D |
| libretro | none | mono only |

Plug-ins read buffers/depth and submit an overlay or a stereo composite. 3D display modes (SBS, anaglyph,
depth-to-stereo) are plug-ins on `video/1`. Azahar stereo and Eden depth are never cut.
