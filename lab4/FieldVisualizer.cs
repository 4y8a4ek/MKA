using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Lab2
{
    public class FieldVisualizer
    {
        private MeshGenerator mesh;
        private List<Triangle2D> triangles;
        private double[] q;

        private double minX, maxX, minY, maxY;
        private double qMin, qMax;

        private const double IsolineStep = 0.1;
        private const double IsolinePadFactor = 0.15;

        public FieldVisualizer(MeshGenerator mesh)
        {
            this.mesh = mesh;
            Extract2DTriangles();
            ComputeQ();
        }

        // === ИСПРАВЛЕНО: BFace использует A/B/C, а не N0/N1/N2 ===
        private void Extract2DTriangles()
        {
            triangles = new List<Triangle2D>();
            if (mesh.Nodes == null || mesh.Nodes.Count == 0) return;

            double z0 = double.MaxValue;
            foreach (var n in mesh.Nodes)
                if (n.Z < z0) z0 = n.Z;

            foreach (var face in mesh.BoundaryFaces)
            {
                var n0 = mesh.Nodes[face.A];
                var n1 = mesh.Nodes[face.B];
                var n2 = mesh.Nodes[face.C];
                if (Math.Abs(n0.Z - z0) < 1e-6 &&
                    Math.Abs(n1.Z - z0) < 1e-6 &&
                    Math.Abs(n2.Z - z0) < 1e-6)
                {
                    triangles.Add(new Triangle2D
                    {
                        I0 = face.A,
                        I1 = face.B,
                        I2 = face.C
                    });
                }
            }
        }

        private void ComputeBounds()
        {
            minX = double.MaxValue; maxX = double.MinValue;
            minY = double.MaxValue; maxY = double.MinValue;

            foreach (var n in mesh.Nodes)
            {
                if (Math.Abs(n.Z) > 1e-6) continue;
                if (n.X < minX) minX = n.X;
                if (n.X > maxX) maxX = n.X;
                if (n.Y < minY) minY = n.Y;
                if (n.Y > maxY) maxY = n.Y;
            }
            if (minX == double.MaxValue) { minX = maxX = 0; minY = maxY = 0; }
        }

        private double EvaluateQ(double x, double y)
        {

            double val = (x * x + y * y) / (maxX * maxX + maxY * maxY);

            // Если хочешь оставить оригинальную линейную функцию (вертикальные полосы), 
            // раскомментируй строку ниже, а параболоид закомментируй:
            // return (x - fieldMinX) / (maxX - fieldMinX);

            return val;
        }

        private void ComputeQ()
        {
            ComputeBounds();
            q = new double[mesh.Nodes.Count];
            qMin = double.MaxValue;
            qMax = double.MinValue;

            for (int i = 0; i < mesh.Nodes.Count; i++)
            {
                var n = mesh.Nodes[i];
                q[i] = EvaluateQ(n.X, n.Y);
                if (q[i] < qMin) qMin = q[i];
                if (q[i] > qMax) qMax = q[i];
            }
        }

        public bool CheckBoundaryConditions(out string message)
        {
            double uLeft = EvaluateQ(minX, (minY + maxY) / 2);
            double uRight = EvaluateQ(maxX, (minY + maxY) / 2);
            bool ok = Math.Abs(uLeft) < 1e-12 && Math.Abs(uRight - 1.0) < 1e-12;
            message = $"u(xmin) = {uLeft:F12}, u(xmax) = {uRight:F12}, " +
                      (ok ? "КУ выполнены" : "КУ НЕ выполнены");
            return ok;
        }

        public void Draw(Graphics g, double scale, double offsetX, double offsetY)
        {
            DrawFieldInsideMesh(g, scale, offsetX, offsetY);
            DrawIsolinesContinuous(g, scale, offsetX, offsetY);
        }

        private void DrawFieldInsideMesh(Graphics g, double scale, double offsetX, double offsetY)
        {
            if (triangles.Count == 0) return;
            var scaleColors = BuildColorScale();

            foreach (var tr in triangles)
            {
                var p0 = TransformXY(mesh.Nodes[tr.I0].X, mesh.Nodes[tr.I0].Y, scale, offsetX, offsetY);
                var p1 = TransformXY(mesh.Nodes[tr.I1].X, mesh.Nodes[tr.I1].Y, scale, offsetX, offsetY);
                var p2 = TransformXY(mesh.Nodes[tr.I2].X, mesh.Nodes[tr.I2].Y, scale, offsetX, offsetY);

                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(new[] { p0, p1, p2 });
                    using (var brush = new PathGradientBrush(path))
                    {
                        brush.CenterPoint = new PointF(
                            (p0.X + p1.X + p2.X) / 3f,
                            (p0.Y + p1.Y + p2.Y) / 3f);
                        brush.SurroundColors = new[]
                        {
                            GetColor(q[tr.I0], scaleColors),
                            GetColor(q[tr.I1], scaleColors),
                            GetColor(q[tr.I2], scaleColors)
                        };
                        g.FillPolygon(brush, new[] { p0, p1, p2 });
                    }
                }
            }
        }

        private Color[] BuildColorScale()
        {
            return new[] { Color.Blue, Color.Cyan, Color.Lime, Color.Yellow, Color.Red };
        }

        private Color GetColor(double value, Color[] scale)
        {
            double t = (value - qMin) / Math.Max(1e-12, qMax - qMin);
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            int idx = (int)(t * (scale.Length - 1));
            return scale[Math.Clamp(idx, 0, scale.Length - 1)];
        }

        private void DrawIsolinesContinuous(Graphics g, double scale, double offsetX, double offsetY)
        {
            double pad = IsolinePadFactor * Math.Max(maxX - minX, maxY - minY);
            double bx0 = minX - pad, bx1 = maxX + pad;
            double by0 = minY - pad, by1 = maxY + pad;
            int nx = 160, ny = 160;

            using (var pen = new Pen(Color.Black, 1.2f))
            {
                double start = Math.Ceiling(qMin / IsolineStep) * IsolineStep;
                for (double level = start; level <= qMax + 1e-12; level += IsolineStep)
                {
                    var polylines = BuildIsolinePolylines(level, bx0, bx1, by0, by1, nx, ny);
                    foreach (var pl in polylines)
                    {
                        if (pl.Count < 2) continue;
                        var pts = new PointF[pl.Count];
                        for (int i = 0; i < pl.Count; i++)
                            pts[i] = TransformXY(pl[i].X, pl[i].Y, scale, offsetX, offsetY);
                        g.DrawLines(pen, pts);
                    }
                }
            }
        }

        private List<List<PointF>> BuildIsolinePolylines(
            double level, double x0, double x1, double y0, double y1, int nx, int ny)
        {
            var segments = new List<(PointF A, PointF B)>();
            double dx = (x1 - x0) / nx;
            double dy = (y1 - y0) / ny;

            for (int i = 0; i < nx; i++)
            {
                double xa = x0 + i * dx, xb = xa + dx;
                for (int j = 0; j < ny; j++)
                {
                    double ya = y0 + j * dy, yb = ya + dy;
                    double q00 = EvaluateQ(xa, ya), q10 = EvaluateQ(xb, ya);
                    double q11 = EvaluateQ(xb, yb), q01 = EvaluateQ(xa, yb);

                    var pts = new List<PointF>(4);
                    AddIntersection(pts, xa, ya, q00, xb, ya, q10, level);
                    AddIntersection(pts, xb, ya, q10, xb, yb, q11, level);
                    AddIntersection(pts, xb, yb, q11, xa, yb, q01, level);
                    AddIntersection(pts, xa, yb, q01, xa, ya, q00, level);

                    if (pts.Count == 2)
                    {
                        segments.Add((pts[0], pts[1]));
                    }
                    else if (pts.Count == 4)
                    {
                        double qc = EvaluateQ((xa + xb) / 2, (ya + yb) / 2);
                        if ((qc - level) * (q00 - level) > 0)
                        {
                            segments.Add((pts[0], pts[1]));
                            segments.Add((pts[2], pts[3]));
                        }
                        else
                        {
                            segments.Add((pts[0], pts[2]));
                            segments.Add((pts[1], pts[3]));
                        }
                    }
                }
            }
            return StitchSegments(segments);
        }

        private void AddIntersection(List<PointF> pts,
            double x1, double y1, double q1,
            double x2, double y2, double q2, double level)
        {
            if ((q1 - level) * (q2 - level) > 0) return;
            if (Math.Abs(q2 - q1) < 1e-15) return;
            double t = (level - q1) / (q2 - q1);
            if (t < 0 || t > 1) return;
            var p = new PointF(
                (float)(x1 + t * (x2 - x1)),
                (float)(y1 + t * (y2 - y1)));
            foreach (var e in pts) if (SamePoint(e, p)) return;
            pts.Add(p);
        }

        private List<List<PointF>> StitchSegments(List<(PointF A, PointF B)> segments)
        {
            var used = new bool[segments.Count];
            var result = new List<List<PointF>>();

            for (int i = 0; i < segments.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                var pl = new List<PointF> { segments[i].A, segments[i].B };

                bool extended = true;
                while (extended)
                {
                    extended = false;
                    for (int j = 0; j < segments.Count; j++)
                    {
                        if (used[j]) continue;
                        var (a, b) = segments[j];
                        if (SamePoint(pl[pl.Count - 1], a)) { pl.Add(b); used[j] = true; extended = true; break; }
                        if (SamePoint(pl[pl.Count - 1], b)) { pl.Add(a); used[j] = true; extended = true; break; }
                        if (SamePoint(pl[0], a)) { pl.Insert(0, b); used[j] = true; extended = true; break; }
                        if (SamePoint(pl[0], b)) { pl.Insert(0, a); used[j] = true; extended = true; break; }
                    }
                }
                result.Add(pl);
            }
            return result;
        }

        private bool SamePoint(PointF a, PointF b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return dx * dx + dy * dy < 1e-8;
        }

        private PointF TransformXY(double x, double y, double scale, double offsetX, double offsetY)
        {
            return new PointF(
                (float)((x - minX) * scale + offsetX),
                (float)((y - minY) * scale + offsetY));
        }

        public class Triangle2D
        {
            public int I0, I1, I2;
        }
    }
}