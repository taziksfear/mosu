using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;
public readonly record struct Vector2d(double X, double Y)
{
    public static Vector2d Zero => default;
    public double Length => Math.Sqrt(X * X + Y * Y);
    public static double Dot(Vector2d a, Vector2d b) => a.X * b.X + a.Y * b.Y;
    public static Vector2d operator +(Vector2d a, Vector2d b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector2d operator -(Vector2d a, Vector2d b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector2d operator *(Vector2d a, double s) => new(a.X * s, a.Y * s);
    public static Vector2d operator /(Vector2d a, double s) => new(a.X / s, a.Y / s);
}
