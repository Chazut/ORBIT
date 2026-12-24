// Shared by the SPT 5 harnesses that load the actual OrbitJson converters.
namespace UnityEngine;

public record struct Vector2(float x, float y);
public record struct Vector3(float x, float y, float z);
public record struct Quaternion(float x, float y, float z, float w);
public record struct Color(float r, float g, float b, float a);
