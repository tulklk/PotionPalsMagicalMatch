extends Node2D
## Plays every effect of the pack in a grid. Open gallery.tscn and press F6.
## 1 to 4: the fire, ice, magic or toxic sheet of each effect (the others keep their own colour).
## G: the greyscale sheets coloured by flipbook_gradient.gdshader and the matching gradient.
## B: a dark, a light or a grass background. Click an effect to replay it.
## It reads flipbooks.json, so keep this folder inside the pack folder.

const FlipbookSpriteScript := preload("../flipbook_sprite.gd")
const COLOURS := ["fire", "ice", "magic", "toxic"]
const BACKGROUNDS := [Color(0.13, 0.14, 0.21), Color(0.9, 0.88, 0.83), Color(0.36, 0.6, 0.24)]

var _pack := ""
var _effects := {}          # effect name -> {"loop": bool, "colours": {colour: file}, "own": colour}
var _names: Array[String] = []
var _cells: Array = []      # [effect name, FlipbookSprite, Label, wait before a replay]
var _colour := ""
var _grey := false
var _bg_index := 0
var _bg: ColorRect
var _help: Label
var _columns := 8
var _rows := 4


func _ready() -> void:
	_pack = get_script().resource_path.get_base_dir().path_join("../..").simplify_path()
	var data = JSON.parse_string(FileAccess.get_file_as_string(_pack.path_join("flipbooks.json")))
	if data == null:
		push_error("flipbooks.json not found next to the godot folder")
		return
	for s in data["sheets"]:
		if int(s["frame_size"]) != 256:
			continue
		var e: Dictionary = _effects.get(s["effect"], {"loop": s["loop"], "colours": {}, "own": ""})
		e["colours"][s["colour"]] = s["file"]
		if s.get("main", false):
			e["own"] = s["colour"]
		_effects[s["effect"]] = e
	for n in _effects:
		var e: Dictionary = _effects[n]
		if e["own"] == "":
			e["own"] = _first_colour(n)
		_names.append(n)
	# loops first, then the one shots
	_names.sort_custom(func(a: String, b: String) -> bool:
		var la: bool = _effects[a]["loop"]
		var lb: bool = _effects[b]["loop"]
		if la != lb:
			return la
		return a < b)

	_columns = clampi(ceili(sqrt(_names.size() * 2.0)), 1, 8)
	_rows = ceili(float(_names.size()) / _columns)
	_bg = ColorRect.new()
	# the background lets clicks through, so a click on an effect replays it
	_bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(_bg)
	for n in _names:
		var sp = FlipbookSpriteScript.new()
		sp.hframes = 6
		sp.vframes = 6
		sp.loop = _effects[n]["loop"]
		add_child(sp)
		var label := Label.new()
		label.text = n.replace("_loop", "").replace("_", " ")
		label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		label.add_theme_font_size_override("font_size", 13)
		add_child(label)
		_cells.append([n, sp, label, 0.0])
	_help = Label.new()
	_help.text = "1-4 colour   B background   click: replay"
	if _has_grey():
		_help.text = "1-4 colour   G greyscale + gradient   B background   click: replay"
	_help.add_theme_font_size_override("font_size", 16)
	add_child(_help)
	_apply()
	get_viewport().size_changed.connect(_layout)
	_layout()


# the free pack has no greyscale sheets and no gradient shader
func _has_grey() -> bool:
	return ResourceLoader.exists(get_script().resource_path.get_base_dir().path_join("../flipbook_gradient.gdshader")) \
		and _names.size() > 0 and _effects[_names[0]]["colours"].has("greyscale")


func _first_colour(n: String) -> String:
	for c in COLOURS:
		if _effects[n]["colours"].has(c):
			return c
	return "greyscale"


func _layout() -> void:
	var view := get_viewport_rect().size
	var cell := minf((view.x - 20.0) / _columns, (view.y - 50.0) / _rows - 18.0)
	var left := (view.x - cell * _columns) * 0.5
	_bg.size = view
	_bg.color = BACKGROUNDS[_bg_index]
	_help.position = Vector2(12, 8)
	for i in _cells.size():
		var sp: Sprite2D = _cells[i][1]
		var label: Label = _cells[i][2]
		var x := left + (i % _columns) * cell
		var y := 40.0 + floorf(float(i) / _columns) * (cell + 18.0)
		sp.scale = Vector2.ONE * (cell / 256.0)
		sp.position = Vector2(x + cell * 0.5, y + cell * 0.5)
		label.position = Vector2(x, y + cell - 4.0)
		label.size = Vector2(cell, 18.0)
	var ink := Color(0.15, 0.15, 0.2) if _bg_index == 1 else Color(0.92, 0.92, 0.96)
	_help.add_theme_color_override("font_color", ink)
	for c in _cells:
		(c[2] as Label).add_theme_color_override("font_color", ink)


func _apply() -> void:
	for c in _cells:
		var n: String = c[0]
		var sp = c[1]
		var e: Dictionary = _effects[n]
		var colour: String = _colour if _colour != "" and e["colours"].has(_colour) else e["own"]
		if _grey:
			sp.texture = load(_pack.path_join(e["colours"]["greyscale"]))
			var m := ShaderMaterial.new()
			m.shader = load(get_script().resource_path.get_base_dir().path_join("../flipbook_gradient.gdshader"))
			m.set_shader_parameter("gradient", load(get_script().resource_path.get_base_dir().path_join("../gradients/%s.tres" % colour)))
			sp.material = m
		else:
			sp.texture = load(_pack.path_join(e["colours"][colour]))
			sp.material = null
		sp.play()


func _process(delta: float) -> void:
	# a one shot plays again a moment after it ends, so the grid never goes empty
	for c in _cells:
		var sp = c[1]
		if not sp.loop and not sp.playing:
			c[3] += delta
			if c[3] > 0.8:
				c[3] = 0.0
				sp.play()


func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventKey and event.pressed and not event.echo:
		var key: int = event.physical_keycode if event.physical_keycode >= KEY_1 and event.physical_keycode <= KEY_4 else event.keycode
		if key >= KEY_1 and key <= KEY_4:
			_colour = COLOURS[key - KEY_1]
			_apply()
		elif key == KEY_G and _has_grey():
			_grey = not _grey
			_apply()
		elif key == KEY_B:
			_bg_index = (_bg_index + 1) % BACKGROUNDS.size()
			_layout()
	elif event is InputEventMouseButton and event.pressed and event.button_index == MOUSE_BUTTON_LEFT:
		for c in _cells:
			var sp = c[1]
			if sp.get_rect().has_point(sp.to_local(get_global_mouse_position())):
				sp.play()
