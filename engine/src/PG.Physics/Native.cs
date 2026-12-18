using System.Numerics;
using System.Runtime.InteropServices;

namespace PG.Simulation;

/// <summary>Вызовы engine/native/pg_physics.c. Порядок полей обязан совпадать.</summary>
internal static unsafe partial class Native
{
    private const string Library = "pgphysics";

    [StructLayout(LayoutKind.Sequential)]
    public struct BodyDesc
    {
        public int Motion, Shape, Sensor, LockRotation, User;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity, Size, Center;
        public float Mass, Friction, Bounce, Gravity;
        public float* Heights;
        public int CountX, CountZ;
        public ulong Layer, CollidesWith;
        public nint Solid;
        public Vector3 Scale;
        public float Low, High;
        public nint Field;
        public int Planar;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Move { public int User; public Vector3 Position; public Quaternion Rotation; public Vector3 Velocity; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Touch { public int A, B, Sensor, End; public Vector3 Point, Normal; public float Speed; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Push { public int User; public Vector3 Point, Normal; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Hit { public int Found, User; public Vector3 Point, Normal; public float Fraction; }

    [StructLayout(LayoutKind.Sequential)]
    public struct JointDesc
    {
        public int Kind, User, Limited;
        public ulong A, B;
        public Vector3 AnchorA;
        public Quaternion RotationA;
        public Vector3 AnchorB;
        public Quaternion RotationB;
        public float Low, High, Hertz, Damping, Friction, Length, Force;
    }

    [LibraryImport(Library)] public static partial int pg_lock(byte* to);
    [LibraryImport(Library)] public static partial ulong pg_joint_create(nint world, JointDesc* desc);
    [LibraryImport(Library)] public static partial void pg_joint_destroy(ulong joint);
    [LibraryImport(Library)] public static partial void pg_ignore(nint world, ulong a, ulong b);
    [LibraryImport(Library)] public static partial int pg_broken(nint world, int* result, int max);
    [LibraryImport(Library)] public static partial nint pg_mesh_create(Vector3* points, int count, int* indices, int triangles);
    [LibraryImport(Library)] public static partial void pg_mesh_destroy(nint mesh);
    [LibraryImport(Library)] public static partial void pg_field_destroy(nint field);
    [LibraryImport(Library)] public static partial nint pg_parts_create(Vector3* points, int* starts, int count);
    [LibraryImport(Library)] public static partial int pg_parts_count(nint parts);
    [LibraryImport(Library)] public static partial float pg_hull_volume(Vector3* points, int count);
    [LibraryImport(Library)] public static partial void pg_parts_destroy(nint parts);
    [LibraryImport(Library)] public static partial int pg_parts_lines(nint parts, Vector3* to, int max);
    [LibraryImport(Library)] public static partial nint pg_create(float gravity, int threads);
    [LibraryImport(Library)] public static partial void pg_destroy(nint world);
    [LibraryImport(Library)] public static partial ulong pg_body_create(nint world, BodyDesc* desc);
    [LibraryImport(Library)] public static partial void pg_body_destroy(ulong body);
    [LibraryImport(Library)] public static partial void pg_body_place(ulong body, Vector3* position, Quaternion* rotation);
    [LibraryImport(Library)] public static partial void pg_body_drive(ulong body, Vector3* position, Quaternion* rotation, float step);
    [LibraryImport(Library)] public static partial void pg_body_velocity(ulong body, Vector3* velocity);
    [LibraryImport(Library)] public static partial void pg_step(nint world, float step, int parts);
    [LibraryImport(Library)] public static partial int pg_moves(nint world, Move* result, int max);
    [LibraryImport(Library)] public static partial int pg_touches(nint world, Touch* result, int max);
    [LibraryImport(Library)] public static partial int pg_slide(nint world, ulong self, Vector3* position, Vector3* velocity,
                                                                 float bottom, float top, float radius, float force, float step, ulong layers, Push* hits, int max);
    [LibraryImport(Library)] public static partial void pg_body_push(ulong body, Vector3* force, Vector3* point, int wake);
    [LibraryImport(Library)] public static partial void pg_body_pose(ulong body, Vector3* position, Quaternion* rotation);
    [LibraryImport(Library)] public static partial void pg_body_point_velocity(ulong body, Vector3* point, Vector3* to);
    [LibraryImport(Library)] public static partial Hit pg_sweep(nint world, ulong self, Vector3* from, Vector3* way, float radius, ulong layers);
    [LibraryImport(Library)] public static partial int pg_inside(nint world, Vector3* center, float radius, ulong layers, int* result, int max);
}
