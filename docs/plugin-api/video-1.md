# `video/1`

Header `native/include/is2l_video.h`; SDK `IVideoTap` (needs `video.tap`). A core fills per-screen buffers, an
optional depth buffer or second eye, and layout hints. Caps bits `IS2L_VIDEO_MONO|STEREO|DEPTH|COMPOSITE`.

A core library exposes the surface through the function types in the header (`is2l_video_caps_fn`,
`is2l_video_read_fn`, `is2l_video_depth_fn`) or through the `screen` slot of `is2l-core/1`, which already carries the
optional `second_eye` and `depth`. A core that exports nothing reports mono only.

Plug-ins read buffers and depth and submit an overlay or a stereo composite. Display modes such as side by side,
anaglyph or depth-to-stereo are plug-ins on `video/1`.

The Dev Kit itself runs no core, so `video/1` has nothing to read until a core host plug-in registers one.
