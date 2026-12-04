class_name FlipbookSprite
extends Sprite2D
## Plays a flipbook sheet from this pack on a Sprite2D.
## Set the texture to a sheet, keep Hframes 6 and Vframes 6, press play.
## A loop runs for ever; a one shot emits `finished` and hides itself (or frees itself).

signal finished

## Frames a second. The sheets are made for 24.
@export_range(1.0, 120.0) var fps := 24.0
## On for the *_loop sheets, off for the one shots.
@export var loop := true
## Start by itself when the node enters the scene.
@export var autoplay := true
## A one shot removes itself from the scene when it ends.
@export var free_when_finished := false

var playing := false
var _time := 0.0

func _ready() -> void:
	if autoplay:
		play()

## Starts from the first frame.
func play() -> void:
	_time = 0.0
	frame = 0
	visible = true
	playing = true

func stop() -> void:
	playing = false

func _process(delta: float) -> void:
	if not playing:
		return
	_time += delta
	var count := hframes * vframes
	var f := int(_time * fps)
	if loop:
		frame = f % count
	elif f >= count:
		playing = false
		visible = false
		finished.emit()
		if free_when_finished:
			queue_free()
	else:
		frame = f
