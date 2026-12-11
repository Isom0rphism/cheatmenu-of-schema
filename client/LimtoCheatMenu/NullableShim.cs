// 兼容 shim：IL2CPP 的 interop 程序集（Il2Cppmscorlib）里没有
// System.Runtime.CompilerServices.NullableAttribute，而 Roslyn 在
// 某些 lambda / 泛型推断场景仍会要求它存在。
// 这里补一个最小实现，避免 CS0656。
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class NullableAttribute : Attribute
    {
        public NullableAttribute(byte value)
        {
        }

        public NullableAttribute(byte[] value)
        {
        }
    }

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class NullableContextAttribute : Attribute
    {
        public NullableContextAttribute(byte value)
        {
        }
    }
}
