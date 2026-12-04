Cartoon VFX Flipbooks Lite (free), by Dimension Almios
=====================================================

6 free cartoon effects as sprite sheets, for any engine: a dark outline, flat tones, and
pieces that shrink to nothing instead of fading out.

sheets/      one PNG per effect and colour: 36 frames in a 6 x 6 grid, 256 px a frame
             (a 1536 x 1536 image), RGBA with straight alpha.
frames/      the same frames as separate PNG files (00.png to 35.png in one folder per effect
             and colour), for engines that take a list of images: GDevelop, Construct, GameMaker.
rpgmaker/    the same sheets in the animation layout of RPG Maker MV and MZ (cells of 192 x 192 px,
             5 per row, 18 cells per effect) with 21 ready database animations. Open
             merge_animations.html in your browser (offline), give it your project's
             data/Animations.json and Animations_almios.json, save the file it returns over
             yours (keep a copy first), then copy the PNG sheets into img/animations (in MZ,
             create that folder). Keep the blend on Normal. The engine plays an animation
             once: the ready loops play twice (2.4 s). Played in the official RPG Maker MV
             core scripts (1.6.1); MZ plays them with its MV player (read in
             its core scripts); not opened in the editor itself.
previews/    one GIF per effect, to look at it without an engine.
godot/       flipbook_sprite.gd, a Sprite2D script that plays a sheet, and gallery/gallery.tscn,
             a scene that plays the 6 effects (1 to 4: colour). Godot 4.3 and newer.
             With two of our flipbook packs in one Godot project, keep the godot/ folder of
             one of them only: flipbook_sprite.gd is the same file in all of them, and two
             copies stop Godot with a class_name error.
flipbooks.json   the list of every sheet: grid, frame size, loop or one shot, speed.

5 effects come in four colours (fire, ice, magic, toxic); smoke_puff comes in its own colour.
21 sheets in all.

Loops:     fire_loop, sparkle_loop, energy_ball_loop
One shots: hit_spark, smoke_puff, shockwave

A loop plays from frame 0 to 35 and starts again without a jump. A one shot ends on an
empty frame.

How to use a sheet
------------------
Godot 4: Sprite2D, Hframes 6, Vframes 6, animate `frame` from 0 to 35 at 24 frames a second;
         or put godot/flipbook_sprite.gd on the Sprite2D.
Unity:   Sprite Mode Multiple, slice Grid By Cell Count 6 x 6; or a Particle System with
         Texture Sheet Animation, tiles 6 x 6.
Unreal:  Niagara: a sprite renderer with Sub Image Size 6 x 6 and the SubUV Animation module.
Any other engine: a 6 x 6 grid, read row by row from the top left.

Blend with normal alpha.

The full pack
-------------
The paid pack has 30 effects (these 6 and 24 more), every sheet also at 512 px a frame,
a greyscale sheet per effect that you colour with your own gradient, and every sheet as
a transparent WebM video for OBS, Foundry VTT and video editors.

Made by code
------------
Every sheet is drawn by a program (shapes and their distances), not painted and not made
with an image AI. Code written with the help of an AI assistant, reviewed and tested by hand.

Licence: see LICENSE.txt.
