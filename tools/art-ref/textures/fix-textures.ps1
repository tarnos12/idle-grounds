# In-house pixel fixes for the ART-SPEC 3.11 seamless textures (v6.57). Reads the DELIVERED files, writes the game copies.
#   powershell -ExecutionPolicy Bypass -File tools/art-ref/textures/fix-textures.ps1 -Delivered <folder with the unzipped zips> -Out Assets/_Project/Art/Incoming
# What it does (one function per problem, see Main):
#   Reseam   the artist's "equalised" border leaves a band of smeared streaks; the band is replaced by the texture's own middle along the cheapest cut
#   Erase    bright landmarks that come back every 8 cells (white flower crosses), filled from the pixels around
#   Calm     one hue pulled toward the floor's own tone (rust dust), keeps its brightness
#   Clone    a stroke (cart tracks) covered with another, clean part of the same texture
#   Tint     multiply
#   Wisps    the sea's light crests as a transparent layer (4 alpha steps)
param([Parameter(Mandatory)][string]$Delivered, [Parameter(Mandatory)][string]$Out)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public class Tex {
  public int w, h; public int[] p;
  public static Tex Load(string f) { using (var b = new Bitmap(f)) { var t = new Tex { w = b.Width, h = b.Height, p = new int[b.Width * b.Height] };
    var d = b.LockBits(new Rectangle(0, 0, t.w, t.h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); Marshal.Copy(d.Scan0, t.p, 0, t.p.Length); b.UnlockBits(d); return t; } }
  public void Save(string f) { using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb)) { var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
    Marshal.Copy(p, 0, d.Scan0, p.Length); b.UnlockBits(d); b.Save(f, ImageFormat.Png); } }
  static int M(int a, int n) { a %= n; return a < 0 ? a + n : a; }
  public int At(int x, int y) { return p[M(y, h) * w + M(x, w)]; }
  static int R(int c) { return (c >> 16) & 255; } static int G(int c) { return (c >> 8) & 255; } static int B(int c) { return c & 255; }
  static float L(int c) { return R(c) * 0.3f + G(c) * 0.59f + B(c) * 0.11f; }
  static int Rgb(int a, float r, float g, float b) { return (a << 24) | (C(r) << 16) | (C(g) << 8) | C(b); } static int C(float v) { return Math.Max(0, Math.Min(255, (int)(v + 0.5f))); }
  static int D(int a, int b) { return Math.Abs(R(a) - R(b)) + Math.Abs(G(a) - G(b)) + Math.Abs(B(a) - B(b)); }
  Tex Turn() { var t = new Tex { w = h, h = w, p = new int[p.Length] }; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.p[x * h + y] = p[y * w + x]; return t; }
  // closed cheapest path (one depth per column) between depth a and b, for the edge at the top (dir 1) or bottom (dir -1)
  int[] Cut(int a, int b, int dir) {
    int n = b - a + 1; var cost = new float[w, n];
    for (int x = 0; x < w; x++) for (int k = 0; k < n; k++) { int y = dir > 0 ? a + k : h - 1 - a - k; cost[x, k] = D(At(x, y), At(x, y + h / 2)) + D(At(x, y + dir), At(x, y + dir + h / 2)) + 2; }
    float best = float.MaxValue; int[] res = null;
    for (int s = 0; s < n; s += Math.Max(1, n / 24)) {
      var f = new float[w, n]; var from = new sbyte[w, n];
      for (int k = 0; k < n; k++) f[0, k] = k == s ? cost[0, k] : 1e9f;
      for (int x = 1; x < w; x++) for (int k = 0; k < n; k++) { float m = 1e9f; for (int d = -2; d <= 2; d++) { int q = k + d; if (q < 0 || q >= n) continue; float v = f[x - 1, q] + Math.Abs(d) * 3; if (v < m) { m = v; from[x, k] = (sbyte)d; } } f[x, k] = m + cost[x, k]; }
      if (f[w - 1, s] < best) { best = f[w - 1, s]; res = new int[w]; int k = s; for (int x = w - 1; x >= 0; x--) { res[x] = a + k; k += from[x, k]; } }
    }
    return res; }
  Tex ReseamRows(int a, int b) { var top = Cut(a, b, 1); var bot = Cut(a, b, -1); var t = new Tex { w = w, h = h, p = new int[p.Length] };
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.p[y * w + x] = y < top[x] || h - 1 - y < bot[x] ? At(x, y + h / 2) : At(x, y); return t; }
  public Tex Reseam(int a, int b) { return ReseamRows(a, b).Turn().ReseamRows(a, b).Turn(); }
  public Tex ReseamX(int a, int b) { return Turn().ReseamRows(a, b).Turn(); }
  public int Erase(float over) { var q = (int[])p.Clone(); int n = 0;
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { bool hit = false; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (L(At(x + dx, y + dy)) > over) hit = true; if (!hit) continue;
      var l = new List<int>(); for (int dy = -6; dy <= 6; dy++) for (int dx = -6; dx <= 6; dx++) { int c = At(x + dx, y + dy); if (Math.Max(Math.Abs(dx), Math.Abs(dy)) >= 4 && L(c) < over - 20) l.Add(c); }
      if (l.Count == 0) continue; q[y * w + x] = l[(x * 7 + y * 13) % l.Count]; n++; } p = q; return n; }
  public void Calm(float share) { double r = 0, g = 0, b = 0; int m = 0; foreach (int c in p) if (R(c) < B(c)) { r += R(c); g += G(c); b += B(c); m++; } double l0 = (r * 0.3 + g * 0.59 + b * 0.11) / m; r /= m; g /= m; b /= m;
    for (int i = 0; i < p.Length; i++) { int c = p[i]; float warm = (R(c) - B(c) + 6) / 30f; if (warm <= 0) continue; float k = share * Math.Min(1, warm), s = (float)((L(c) * 0.5 + l0 * 0.5) / l0); p[i] = Rgb(255, (float)(R(c) + (r * s - R(c)) * k), (float)(G(c) + (g * s - G(c)) * k), (float)(B(c) + (b * s - B(c)) * k)); } }
  public void Tint(float r, float g, float b) { for (int i = 0; i < p.Length; i++) p[i] = Rgb((p[i] >> 24) & 255, R(p[i]) * r, G(p[i]) * g, B(p[i]) * b); }
  public void Clone(float width, int[][] strokes) { var d = new float[p.Length]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float m = 1e9f; foreach (var s in strokes) for (int i = 0; i + 3 < s.Length; i += 2) for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++) { float ax = s[i] + ox * w, ay = s[i + 1] + oy * h, bx = s[i + 2] + ox * w, by = s[i + 3] + oy * h, vx = bx - ax, vy = by - ay, t = Math.Max(0, Math.Min(1, ((x - ax) * vx + (y - ay) * vy) / (vx * vx + vy * vy))); float ex = x - ax - vx * t, ey = y - ay - vy * t; m = Math.Min(m, (float)Math.Sqrt(ex * ex + ey * ey)); } d[y * w + x] = m; }
    float best = 1e18f; int bx0 = 0, by0 = 0; for (int sy = 0; sy < h; sy += 4) for (int sx = 0; sx < w; sx += 4) { float c = 0; for (int y = 0; y < h; y += 2) for (int x = 0; x < w; x += 2) { float e = d[y * w + x]; if (e > width + 3) continue; if (d[M(y + sy, h) * w + M(x + sx, w)] < width + 1) c += 900; if (e > width - 3) c += D(At(x, y), At(x + sx, y + sy)); } if (c < best) { best = c; bx0 = sx; by0 = sy; } }
    var q = (int[])p.Clone(); for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float f = ((x * 73 ^ y * 151) % 7) * 0.5f; if (d[y * w + x] < width - f) q[y * w + x] = At(x + bx0, y + by0); } p = q; Console.WriteLine("clone from +" + bx0 + ",+" + by0); }
  public static Tex Wisps(Tex sea, float lo, float hi) { var t = new Tex { w = sea.w, h = sea.h, p = new int[sea.p.Length] }; int n = 0, s = 2;      // the crests, smoothed (no dither) and shifted, so they never lie on their own cloud
    for (int y = 0; y < t.h; y++) for (int x = 0; x < t.w; x++) { float l = 0; for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++) l += L(sea.At(x + 380 + dx * s, y + 260 + dy * s)); l /= 49; float k = (l - lo) / (hi - lo); if (k <= 0) continue; int a = k > 0.75f ? 84 : k > 0.5f ? 64 : k > 0.25f ? 44 : 24; n++; t.p[y * t.w + x] = Rgb(a, 0x7C, 0x9F, 0xB4); }
    Console.WriteLine("wisps cover " + (100.0 * n / t.p.Length).ToString("0.0") + " %"); return t; }
  public float Lum(float share) { var l = new float[p.Length]; for (int i = 0; i < l.Length; i++) l[i] = L(p[i]); Array.Sort(l); return l[(int)((l.Length - 1) * share)]; }
}
'@
function In([string]$name) { (Get-ChildItem -LiteralPath $Delivered -Recurse -Filter $name | Where-Object { $_.DirectoryName -notlike '*preview*' } | Select-Object -First 1).FullName }
$isl = Join-Path (Resolve-Path $Out) 'islands'; $sky = Join-Path (Resolve-Path $Out) 'sky'

$t = [Tex]::Load((In 'island_mine_tex_ground_256x256.png')); $t = $t.Reseam(16, 60); $t.Calm(0.85); $t.Save("$isl\island_mine_tex_ground_256x256.png")
$t = [Tex]::Load((In 'island_mine_tex_patch_256x256.png')); $t = $t.Reseam(16, 60)
$t.Clone(11, [int[][]]@([int[]]@(232,40,185,80,130,110,50,152), [int[]]@(232,40,150,98,112,130,99,165,105,200,132,216))); $t.Save("$isl\island_mine_tex_patch_256x256.png")
$t = [Tex]::Load((In 'island_mine_tex_cliff_256x96.png')); $t.Tint(0.90, 0.96, 1.08); $t.Save("$isl\island_mine_tex_cliff_256x96.png")
$t = [Tex]::Load((In 'island_center_tex_ground_256x256.png')); $t = $t.Reseam(12, 56); "flower pixels: " + $t.Erase(170); $t.Save("$isl\island_center_tex_ground_256x256.png")
$t = [Tex]::Load((In 'island_center_tex_patch_256x256.png')); $t = $t.Reseam(12, 56); $t.Save("$isl\island_center_tex_patch_256x256.png")
$sea = [Tex]::Load((In 'sky_sea_base_1024x1024.png')); $sea = $sea.Reseam(56, 170); $sea.Save("$sky\sky_sea_base_1024x1024.png")
"sea brightness 50/75/90/99 %: " + (0.5, 0.75, 0.9, 0.99 | ForEach-Object { [int]$sea.Lum($_) })
[Tex]::Wisps($sea, $sea.Lum(0.80), $sea.Lum(0.97)).Save("$sky\sky_sea_wisps_1024x1024.png")
