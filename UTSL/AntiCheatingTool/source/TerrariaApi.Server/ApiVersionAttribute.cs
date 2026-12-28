using System;

namespace TerrariaApi.Server;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ApiVersionAttribute : Attribute
{
	public ApiVersionAttribute(int major, int minor)
	{
	}
}
