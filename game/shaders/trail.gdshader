// Ground trodden by people: TEXTURE.r = how trodden each metre of ground is, spread softly.
// Bare earth shows in patches first, then as a ragged track; heavy use keeps it dark under snow.
shader_type canvas_item;

uniform float px_per_metre = 4.0;
uniform vec3 dirt_color : source_color = vec3(0.6, 0.48, 0.32);
uniform vec3 dirt_dark : source_color = vec3(0.5, 0.38, 0.26);
uniform vec3 snow_shade : source_color = vec3(0.72, 0.77, 0.84);
uniform float snow = 0.0;
uniform float wet = 0.0;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
global uniform vec4 weather;

varying vec2 world;

void vertex() {
	world = VERTEX / px_per_metre;
}

void fragment() {
	// Softened by half a metre around: a slanting line of squares is as even as a straight one.
	vec2 h = TEXTURE_PIXEL_SIZE * 0.6;
	float worn = (texture(TEXTURE, UV).r + texture(TEXTURE, UV + vec2(h.x, 0.0)).r + texture(TEXTURE, UV - vec2(h.x, 0.0)).r
		+ texture(TEXTURE, UV + vec2(0.0, h.y)).r + texture(TEXTURE, UV - vec2(0.0, h.y)).r) / 5.0;
	if (worn < 0.02) discard;
	worn = min(worn * 2.2, 1.0); // wide enough for two
	float n1 = texture(noise, world * 0.045).r;
	float n2 = texture(noise, world * 0.21 + 0.37).r;
	float bare = worn + (n1 - 0.5) * 0.3 + (n2 - 0.5) * 0.35;
	// The middle of a heavily used way is trodden clean, its sides stay ragged.
	float alpha = smoothstep(0.2, 0.6, bare) * mix(0.55, 0.95, smoothstep(0.3, 0.8, worn));
	vec3 col = mix(dirt_dark, dirt_color, smoothstep(0.25, 0.75, n2 * 0.6 + worn * 0.4));
	col = mix(col, col * vec3(0.78, 0.76, 0.74), max(wet, weather.x));
	if (snow > 0.001) {
		float kept = smoothstep(0.45, 0.8, worn);
		col = mix(col, snow_shade, snow * mix(0.9, 0.35, kept));
		alpha *= 1.0 - smoothstep(0.1, 0.6, snow) * (1.0 - kept);
	}
	COLOR = vec4(col, alpha);
}
