extends Node3D
## Poses Death's torso bones and checks that the boombox (under the BoneAttachment3D on
## Torso.0) follows the bone; saves a screenshot per pose.
## godot --path . res://tests/death_boombox_test.tscn -- --windowed --background --shots=<dir>

const POSES := [Vector3.ZERO, Vector3(0.5, 0, 0), Vector3(0, 0.8, 0), Vector3(-0.4, 0, 0.6)]

func _ready() -> void:
	var death: Node = load("res://scenes/death.tscn").instantiate()
	add_child(death)
	var skel: Skeleton3D = death.find_child("Skeleton3D", true, false)
	var att: BoneAttachment3D = skel.find_child("*", true, false) as BoneAttachment3D
	var box: Node3D = death.find_child("Boombox_proxy", true, false)
	print("path: ", death.get_path_to(box), "  bone_name=", att.bone_name)
	var bone := skel.find_bone("Torso.0")
	var cam := Camera3D.new()
	add_child(cam)
	cam.position = Vector3(0, 2.5, 6)
	cam.look_at(Vector3(0, 2.5, 0))
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-30, 20, 0)
	add_child(sun)
	var dir := ""
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--shots="): dir = a.substr(8)
	var rest := -1.0  # the boombox's distance from the bone: a rigid prop keeps it in every pose
	var worst := 0.0
	for i in POSES.size():
		skel.set_bone_pose_rotation(bone, Quaternion.from_euler(POSES[i]))
		for j in 3: await get_tree().process_frame
		var bone_pos := (skel.global_transform * skel.get_bone_global_pose(bone)).origin
		var dist := (box.global_transform.origin - bone_pos).length()
		if rest < 0.0: rest = dist
		var drift := dist - rest
		worst = maxf(worst, absf(drift))
		print("pose ", i, " box ", box.global_transform.origin, " bone ", bone_pos, " distance drift ", drift)
		if dir != "":
			await RenderingServer.frame_post_draw
			get_viewport().get_texture().get_image().save_png("%s/pose%d.png" % [dir, i])
	print("RESULT ", "OK" if worst < 0.001 else "DRIFT", " worst=", worst)
	get_tree().quit()
