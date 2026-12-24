// The per-voxel and per-pixel loops of tools/build_cumulus.py and tools/render_cumulus.py, which compile it on first use.
// Volumes are indexed x + nx * (y + ny * z); positions are metres, a voxel's centre at (i + 0.5) * voxel.
#include <math.h>
#include <stdint.h>
#include <stdlib.h>

typedef struct {
	float centre[3], radius, axis[3], flat, side[3], stretch, wave[3][4]; // wave: direction times frequency, phase
	float blend, lumps;
	int32_t index, lo[3], hi[3];
} Head;

static float clampf(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
static float dot3(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }

// `count` volumes on a coarse grid (cell metres) at a point, linear between.
static inline void grids_at(const float *grid, int count, const int *size, float cell, const float *p, float *out) {
	int i[3];
	float f[3];
	for (int a = 0; a < 3; a++) {
		float q = clampf(p[a] / cell - 0.5f, 0.0f, size[a] - 1.001f);
		i[a] = (int)q;
		f[a] = q - i[a];
	}
	size_t row = size[0], plane = row * size[1], base = i[0] + row * i[1] + plane * i[2];
	for (int a = 0; a < count; a++) {
		const float *w = grid + a * plane * size[2] + base;
		float v = 0.0f;
		for (int c = 0; c < 8; c++)
			v += ((c & 1) ? f[0] : 1 - f[0]) * ((c & 2) ? f[1] : 1 - f[1]) * ((c & 4) ? f[2] : 1 - f[2])
					* w[(c & 1) + ((c >> 1) & 1) * row + (c >> 2) * plane];
		out[a] = v;
	}
}

static float grid_at(const float *grid, const int *size, float cell, const float *p) {
	float out;
	grids_at(grid, 1, size, cell, p, &out);
	return out;
}

// The turbulence at a point.
static void warp_at(const float *warp, const int *size, float cell, const float *p, float *out) {
	grids_at(warp, 3, size, cell, p, out);
}

void warp_points(const float *warp, const int *size, float cell, const float *points, long count, float *out) {
#pragma omp parallel for
	for (long i = 0; i < count; i++)
		warp_at(warp, size, cell, points + 3 * i, out + 3 * i);
}

// Joins the heads to the distance volume, in their order: the smaller distance, blended over head.blend metres.
void join(float *distance, int32_t *owner, const int *n, float voxel, float band, const Head *heads, int count, const float *warp,
		const int *warp_size, float cell) {
#pragma omp parallel
	{
		float *bent = malloc(sizeof(float) * 3 * n[0] * n[1]);
#pragma omp for schedule(dynamic, 2)
		for (int z = 0; z < n[2]; z++) {
			int needed = 0;
			for (int h = 0; h < count && !needed; h++)
				needed = heads[h].lo[2] <= z && z < heads[h].hi[2];
			if (!needed)
				continue;
			for (int y = 0; y < n[1]; y++)
				for (int x = 0; x < n[0]; x++) {
					float p[3] = {(x + 0.5f) * voxel, (y + 0.5f) * voxel, (z + 0.5f) * voxel}, w[3];
					warp_at(warp, warp_size, cell, p, w);
					for (int a = 0; a < 3; a++)
						bent[3 * (x + n[0] * y) + a] = p[a] + w[a];
				}
			for (int h = 0; h < count; h++) {
				const Head *head = heads + h;
				if (z < head->lo[2] || z >= head->hi[2])
					continue;
				float far = head->radius * (1 + 2 * head->lumps) + 1.6f * fmaxf(band, head->radius);
				float flat = 1 / (head->flat * head->flat) - 1, stretch = 1 / (head->stretch * head->stretch) - 1;
				for (int y = head->lo[1]; y < head->hi[1]; y++)
					for (int x = head->lo[0]; x < head->hi[0]; x++) {
						const float *b = bent + 3 * (x + n[0] * y);
						float q[3] = {b[0] - head->centre[0], b[1] - head->centre[1], b[2] - head->centre[2]};
						float along = dot3(q, head->axis), across = dot3(q, head->side);
						float length = sqrtf(dot3(q, q) + along * along * flat + across * across * stretch) + 1e-3f;
						if (length > far)
							continue;
						float lump = 0;
						for (int k = 0; k < 3; k++)
							lump += sinf(dot3(q, head->wave[k]) / length + head->wave[k][3]);
						float d = (length - head->radius * (1 + 0.6f * head->lumps * lump)) * (0.5f + 0.5f * head->flat);
						size_t v = x + (size_t)n[0] * (y + (size_t)n[1] * z);
						float old = distance[v];
						if (d < old)
							owner[v] = head->index;
						float s = fmaxf(head->blend - fabsf(old - d), 0.0f) / head->blend;
						distance[v] = fminf(old, d) - s * s * head->blend * 0.25f;
					}
			}
		}
		free(bent);
	}
}

// Convolves along one axis (stride between samples, count of them), a row of nx at a time.
static void blur_axis(float *v, size_t nx, size_t stride, int count, const float *weight, int reach, float *copy) {
	for (int i = 0; i < count; i++)
		for (size_t x = 0; x < nx; x++)
			copy[i * nx + x] = v[i * stride + x];
	for (int i = 0; i < count; i++) {
		float *out = v + i * stride;
		for (size_t x = 0; x < nx; x++)
			out[x] = 0;
		for (int k = -reach; k <= reach; k++) {
			const float *in = copy + nx * (size_t)(i + k < 0 ? 0 : i + k >= count ? count - 1 : i + k);
			for (size_t x = 0; x < nx; x++)
				out[x] += weight[abs(k)] * in[x];
		}
	}
}

// Mixes the distance with itself smoothed by sigma metres and shrinks it to `least` of its size, both the more the lower the detail
// (0 to 1, on a coarse grid); where that is 1, `always` of the smoothing is left, in creases `creases` of it.
void soften(float *distance, const int *n, float voxel, float limit, float sigma, float always, float creases, float least, const float *detail,
		const int *size, float cell) {
	size_t nx = n[0], plane = nx * n[1], total = plane * n[2];
	int reach = (int)ceilf(2.5f * sigma / voxel);
	float *weight = malloc(sizeof(float) * (reach + 1)), *smooth = malloc(sizeof(float) * total), sum = 0;
	for (int k = 0; k <= reach; k++) {
		weight[k] = expf(-0.5f * (k * voxel / sigma) * (k * voxel / sigma));
		sum += k ? 2 * weight[k] : weight[k];
	}
	for (int k = 0; k <= reach; k++)
		weight[k] /= sum;
#pragma omp parallel
	{
		float *copy = malloc(sizeof(float) * nx * (n[1] > n[2] ? n[1] : n[2]));
#pragma omp for
		for (int z = 0; z < n[2]; z++) {
			float *slice = smooth + plane * z;
			for (size_t i = 0; i < plane; i++)
				slice[i] = clampf(distance[plane * z + i], -limit, limit);
			for (int y = 0; y < n[1]; y++) {
				float *row = slice + nx * y;
				for (int x = 0; x < n[0]; x++)
					copy[x] = row[x];
				for (int x = 0; x < n[0]; x++) {
					float v = weight[0] * copy[x];
					for (int k = 1; k <= reach; k++)
						v += weight[k] * (copy[x - k < 0 ? 0 : x - k] + copy[x + k >= n[0] ? n[0] - 1 : x + k]);
					row[x] = v;
				}
			}
			blur_axis(slice, nx, nx, n[1], weight, reach, copy);
		}
#pragma omp for
		for (int y = 0; y < n[1]; y++)
			blur_axis(smooth + nx * y, nx, plane, n[2], weight, reach, copy);
#pragma omp for
		for (int z = 0; z < n[2]; z++)
			for (int y = 0; y < n[1]; y++)
				for (int x = 0; x < n[0]; x++) {
					float p[3] = {(x + 0.5f) * voxel, (y + 0.5f) * voxel, (z + 0.5f) * voxel};
					float much = grid_at(detail, size, cell, p);
					size_t i = x + nx * (y + (size_t)n[1] * z);
					float d = clampf(distance[i], -limit, limit);
					d += (smooth[i] - d) * (1 - much * (1 - (smooth[i] < d ? creases : always))); // smaller when smoothed: a crease
					distance[i] = d * (least + (1 - least) * much);
				}
		free(copy);
	}
	free(weight);
	free(smooth);
}

// Dart throwing: takes the points in their order, each only if it keeps factor times the mean radius from all taken before.
void space_out(const float *points, const float *radii, long count, float factor, float cell, uint8_t *taken) {
	enum { BUCKETS = 1 << 20 };
	long *first = malloc(sizeof(long) * BUCKETS), *next = malloc(sizeof(long) * count);
	for (long b = 0; b < BUCKETS; b++)
		first[b] = -1;
#define BUCKET(x, y, z) (((x) * 73856093u ^ (y) * 19349663u ^ (z) * 83492791u) & (BUCKETS - 1))
	for (long i = 0; i < count; i++) {
		const float *p = points + 3 * i;
		unsigned c[3] = {(unsigned)(p[0] / cell) + 1, (unsigned)(p[1] / cell) + 1, (unsigned)(p[2] / cell) + 1};
		taken[i] = 1;
		for (int n = 0; n < 27 && taken[i]; n++)
			for (long j = first[BUCKET(c[0] + n % 3 - 1, c[1] + n / 3 % 3 - 1, c[2] + n / 9 - 1)]; j >= 0; j = next[j]) {
				float d[3] = {p[0] - points[3 * j], p[1] - points[3 * j + 1], p[2] - points[3 * j + 2]};
				float apart = factor * 0.5f * (radii[i] + radii[j]);
				if (dot3(d, d) < apart * apart) {
					taken[i] = 0;
					break;
				}
			}
		if (taken[i]) {
			unsigned b = BUCKET(c[0], c[1], c[2]);
			next[i] = first[b];
			first[b] = i;
		}
	}
	free(first);
	free(next);
}

// Voxels inside with a neighbour outside: position moved onto the surface, normal, owner. Returns how many.
long surface(const float *distance, const int32_t *owner, const int *n, float voxel, long room, float *points, float *normals, int32_t *owners) {
	size_t step[3] = {1, n[0], (size_t)n[0] * n[1]};
	long count = 0;
	for (int z = 2; z < n[2] - 2; z++)
		for (int y = 2; y < n[1] - 2; y++)
			for (int x = 2; x < n[0] - 2; x++) {
				const float *d = distance + x + step[1] * y + step[2] * z;
				if (*d >= 0 || (d[1] < 0 && d[-1] < 0 && d[step[1]] < 0 && d[-(long)step[1]] < 0 && d[step[2]] < 0 && d[-(long)step[2]] < 0))
					continue;
				if (count == room)
					return -1;
				float g[3], p[3] = {x, y, z};
				for (int a = 0; a < 3; a++)
					g[a] = d[2 * step[a]] - d[-2 * (long)step[a]];
				float l = sqrtf(dot3(g, g)) + 1e-9f;
				for (int a = 0; a < 3; a++) {
					normals[3 * count + a] = g[a] / l;
					points[3 * count + a] = (p[a] + 0.5f) * voxel - g[a] / l * *d;
				}
				owners[count++] = owner[d - distance];
			}
	return count;
}

// --- Drawing ---------------------------------------------------------------------------------------------------------------------

typedef struct {
	const uint8_t *data;
	int n[3];
	float voxel, band;
} Volume;

static float sample(const Volume *v, const float *p) {
	int i[3];
	float f[3];
	for (int a = 0; a < 3; a++) {
		float q = p[a] / v->voxel - 0.5f;
		if (!(q >= 0) || q >= v->n[a] - 1)
			return v->band;
		i[a] = (int)q;
		f[a] = q - i[a];
	}
	size_t row = v->n[0], plane = row * v->n[1];
	const uint8_t *d = v->data + i[0] + row * i[1] + plane * i[2];
	float x00 = d[0] + f[0] * (d[1] - d[0]), x10 = d[row] + f[0] * (d[row + 1] - d[row]);
	float x01 = d[plane] + f[0] * (d[plane + 1] - d[plane]), x11 = d[plane + row] + f[0] * (d[plane + row + 1] - d[plane + row]);
	float y0 = x00 + f[1] * (x10 - x00), y1 = x01 + f[1] * (x11 - x01);
	return ((y0 + f[2] * (y1 - y0)) / 127.5f - 1) * v->band;
}

static float march(const Volume *v, const float *o, const float *d, float t, float far, float least, float *open) {
	*open = 1;
	while (t < far) {
		float p[3] = {o[0] + d[0] * t, o[1] + d[1] * t, o[2] + d[2] * t};
		float s = sample(v, p);
		*open = fminf(*open, clampf(s / (0.05f * t + 3), 0, 1));
		if (s < 0.2f)
			return t;
		t += fmaxf(0.7f * s, least);
	}
	return INFINITY;
}

// openness: how open each coarse cell is to the sky, 0 to 1. rgb out, linear; alpha 1 on the cloud.
void draw(const uint8_t *data, const int *n, float voxel, float band, const float *eye, const float *forward, const float *right, const float *up,
		const float *to_sun, int width, int height, float near, float far, const float *openness, const int *open_size, float open_cell, float *image) {
	Volume v = {data, {n[0], n[1], n[2]}, voxel, band};
#pragma omp parallel for schedule(dynamic, 8)
	for (int y = 0; y < height; y++)
		for (int x = 0; x < width; x++) {
			float *out = image + 4 * (x + (size_t)width * y), d[3], open;
			float s = (2 * (x + 0.5f) - width) / height, t = 1 - 2 * (y + 0.5f) / height;
			for (int a = 0; a < 3; a++)
				d[a] = forward[a] + s * right[a] + t * up[a];
			float l = sqrtf(dot3(d, d));
			for (int a = 0; a < 3; a++)
				d[a] /= l;
			float hit = march(&v, eye, d, near, far, 0.3f, &open);
			out[0] = 0.02f, out[1] = 0.09f, out[2] = 0.30f, out[3] = 0;
			if (!isfinite(hit))
				continue;
			float p[3], g[3], off[3];
			for (int a = 0; a < 3; a++)
				p[a] = eye[a] + d[a] * hit;
			for (int a = 0; a < 3; a++) {
				float q[3] = {p[0], p[1], p[2]};
				q[a] += voxel;
				g[a] = sample(&v, q);
				q[a] -= 2 * voxel;
				g[a] -= sample(&v, q);
			}
			l = sqrtf(dot3(g, g)) + 1e-9f;
			for (int a = 0; a < 3; a++) {
				g[a] /= l;
				off[a] = p[a] + g[a] * 5;
			}
			march(&v, off, to_sun, 0, 1500, 2, &open);
			float w[3], sky;
			{ // openness, linear between cells
				int i[3];
				float f[3];
				for (int a = 0; a < 3; a++) {
					float q = clampf(p[a] / open_cell - 0.5f, 0, open_size[a] - 1.001f);
					i[a] = (int)q;
					f[a] = q - i[a];
				}
				sky = 0;
				for (int c = 0; c < 8; c++)
					sky += ((c & 1) ? f[0] : 1 - f[0]) * ((c & 2) ? f[1] : 1 - f[1]) * ((c & 4) ? f[2] : 1 - f[2])
							* openness[i[0] + (c & 1) + (size_t)open_size[0] * (i[1] + ((c >> 1) & 1) + (size_t)open_size[1] * (i[2] + (c >> 2)))];
			}
			float direct = clampf(dot3(g, to_sun) * 0.6f + 0.4f, 0, 1) * open;
			w[0] = 0.72f * direct + 0.34f * sky * (0.75f + 0.25f * g[1]);
			w[1] = 0.71f * direct + 0.36f * sky * (0.75f + 0.25f * g[1]);
			w[2] = 0.68f * direct + 0.40f * sky * (0.75f + 0.25f * g[1]);
			for (int a = 0; a < 3; a++)
				out[a] = w[a];
			out[3] = 1;
		}
}
