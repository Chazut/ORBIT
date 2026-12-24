// Shapes required by the client serializer. Storage tests run without a game process.
namespace UnityEngine;

public readonly record struct Color(float r, float g, float b, float a);
public readonly record struct Quaternion(float x, float y, float z, float w);
public readonly record struct Vector2(float x, float y);
public readonly record struct Vector3(float x, float y, float z);
