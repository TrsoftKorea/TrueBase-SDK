using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using Newtonsoft.Json;

namespace TrueBase.Core.Data
{
    /// <summary>
    /// 메모리에서 값을 숨기고, 밖에서 바꾸면 알아채는 값 타입이 공통으로 갖는 모양입니다.
    /// 저장·전송할 때는 보통 숫자·참거짓과 똑같은 JSON 이 됩니다.
    /// </summary>
    internal interface ISafeValue
    {
        /// <summary>숨긴 값과 확인값이 맞으면 true. 읽기와 달리 어긋나도 알리지 않습니다.</summary>
        bool IsIntact { get; }

        /// <summary>안에 든 보통 값.</summary>
        object Boxed { get; }
    }

    /// <summary>보호 값들이 함께 쓰는 열쇠 만들기와 어긋남 기록.</summary>
    internal static class SafeGuard
    {
        private static uint _seed = NewSeed();
        private static int _broken;

        /// <summary>읽다가 값이 확인값과 어긋난 횟수.</summary>
        internal static int BrokenReads => Volatile.Read(ref _broken);

        // 쓸 때마다 열쇠를 바꾼다 — 같은 값을 다시 넣어도 메모리의 모양이 달라져 "안 바뀐 값 찾기"로 좁힐 수 없다.
        // 여러 스레드가 동시에 불러도 열쇠가 겹칠 뿐 값은 맞는다(열쇠는 값마다 함께 저장한다).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint NextKey()
        {
            var s = _seed;
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            _seed = s;
            return s;
        }

        // 처음 상태(전부 0)가 값 0 으로 읽혀야 한다 — Mix(0, 0) 은 0 이다.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Mix(uint value, uint key) => unchecked(value * 0x9E3779B1u) ^ ((key << 7) | (key >> 25));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Mix(ulong value, uint key)
            => unchecked((uint)((value * 0x9E3779B97F4A7C15ul) >> 32)) ^ ((key << 7) | (key >> 25));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static ulong Wide(uint key) => ((ulong)key << 32) | unchecked(key * 0x85EBCA6Bu);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReportBroken() => Interlocked.Increment(ref _broken);

        private static uint NewSeed()
        {
            var s = unchecked((uint)Guid.NewGuid().GetHashCode());
            return s == 0 ? 2463534242u : s; // 0 이면 열쇠가 영영 0 이다
        }
    }

    /// <summary>
    /// 메모리 조작을 막는 <c>int</c> 입니다. <c>int</c> 자리에 그대로 쓰면 됩니다.
    /// </summary>
    [Serializable, JsonConverter(typeof(SafeValueConverter))]
    public struct SafeInt : IEquatable<SafeInt>, IComparable<SafeInt>, IComparable, IFormattable, ISafeValue
    {
        private uint _hidden, _key, _check;

        public SafeInt(int value)
        {
            _key = SafeGuard.NextKey();
            _hidden = unchecked((uint)value) ^ _key;
            _check = SafeGuard.Mix(unchecked((uint)value), _key);
        }

        public int Value
        {
            get
            {
                var v = _hidden ^ _key;
                if (SafeGuard.Mix(v, _key) != _check) SafeGuard.ReportBroken();
                return unchecked((int)v);
            }
        }

        bool ISafeValue.IsIntact => SafeGuard.Mix(_hidden ^ _key, _key) == _check;
        object ISafeValue.Boxed => Value;

        public static implicit operator int(SafeInt v) => v.Value;
        public static implicit operator SafeInt(int v) => new SafeInt(v);

        public bool Equals(SafeInt other) => Value == other.Value;
        public override bool Equals(object obj) => obj is SafeInt o ? Equals(o) : obj is int i && Value == i;
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(SafeInt other) => Value.CompareTo(other.Value);
        public int CompareTo(object obj) => obj is SafeInt o ? CompareTo(o) : Value.CompareTo(obj);
        public override string ToString() => Value.ToString();
        public string ToString(string format) => Value.ToString(format);
        public string ToString(string format, IFormatProvider provider) => Value.ToString(format, provider);
    }

    /// <summary>
    /// 메모리 조작을 막는 <c>long</c> 입니다. <c>long</c> 자리에 그대로 쓰면 됩니다.
    /// </summary>
    [Serializable, JsonConverter(typeof(SafeValueConverter))]
    public struct SafeLong : IEquatable<SafeLong>, IComparable<SafeLong>, IComparable, IFormattable, ISafeValue
    {
        private ulong _hidden;
        private uint _key, _check;

        public SafeLong(long value)
        {
            _key = SafeGuard.NextKey();
            _hidden = unchecked((ulong)value) ^ SafeGuard.Wide(_key);
            _check = SafeGuard.Mix(unchecked((ulong)value), _key);
        }

        public long Value
        {
            get
            {
                var v = _hidden ^ SafeGuard.Wide(_key);
                if (SafeGuard.Mix(v, _key) != _check) SafeGuard.ReportBroken();
                return unchecked((long)v);
            }
        }

        bool ISafeValue.IsIntact => SafeGuard.Mix(_hidden ^ SafeGuard.Wide(_key), _key) == _check;
        object ISafeValue.Boxed => Value;

        public static implicit operator long(SafeLong v) => v.Value;
        public static implicit operator SafeLong(long v) => new SafeLong(v);

        public bool Equals(SafeLong other) => Value == other.Value;
        public override bool Equals(object obj) => obj is SafeLong o ? Equals(o) : obj is long l && Value == l;
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(SafeLong other) => Value.CompareTo(other.Value);
        public int CompareTo(object obj) => obj is SafeLong o ? CompareTo(o) : Value.CompareTo(obj);
        public override string ToString() => Value.ToString();
        public string ToString(string format) => Value.ToString(format);
        public string ToString(string format, IFormatProvider provider) => Value.ToString(format, provider);
    }

    /// <summary>
    /// 메모리 조작을 막는 <c>float</c> 입니다. <c>float</c> 자리에 그대로 쓰면 됩니다.
    /// </summary>
    [Serializable, JsonConverter(typeof(SafeValueConverter))]
    public struct SafeFloat : IEquatable<SafeFloat>, IComparable<SafeFloat>, IComparable, IFormattable, ISafeValue
    {
        private uint _hidden, _key, _check;

        public SafeFloat(float value)
        {
            var bits = unchecked((uint)BitConverter.SingleToInt32Bits(value));
            _key = SafeGuard.NextKey();
            _hidden = bits ^ _key;
            _check = SafeGuard.Mix(bits, _key);
        }

        public float Value
        {
            get
            {
                var v = _hidden ^ _key;
                if (SafeGuard.Mix(v, _key) != _check) SafeGuard.ReportBroken();
                return BitConverter.Int32BitsToSingle(unchecked((int)v));
            }
        }

        bool ISafeValue.IsIntact => SafeGuard.Mix(_hidden ^ _key, _key) == _check;
        object ISafeValue.Boxed => Value;

        public static implicit operator float(SafeFloat v) => v.Value;
        public static implicit operator SafeFloat(float v) => new SafeFloat(v);

        public bool Equals(SafeFloat other) => Value.Equals(other.Value);
        public override bool Equals(object obj) => obj is SafeFloat o ? Equals(o) : obj is float f && Value.Equals(f);
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(SafeFloat other) => Value.CompareTo(other.Value);
        public int CompareTo(object obj) => obj is SafeFloat o ? CompareTo(o) : Value.CompareTo(obj);
        public override string ToString() => Value.ToString();
        public string ToString(string format) => Value.ToString(format);
        public string ToString(string format, IFormatProvider provider) => Value.ToString(format, provider);
    }

    /// <summary>
    /// 메모리 조작을 막는 <c>double</c> 입니다. <c>double</c> 자리에 그대로 쓰면 됩니다.
    /// </summary>
    [Serializable, JsonConverter(typeof(SafeValueConverter))]
    public struct SafeDouble : IEquatable<SafeDouble>, IComparable<SafeDouble>, IComparable, IFormattable, ISafeValue
    {
        private ulong _hidden;
        private uint _key, _check;

        public SafeDouble(double value)
        {
            var bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
            _key = SafeGuard.NextKey();
            _hidden = bits ^ SafeGuard.Wide(_key);
            _check = SafeGuard.Mix(bits, _key);
        }

        public double Value
        {
            get
            {
                var v = _hidden ^ SafeGuard.Wide(_key);
                if (SafeGuard.Mix(v, _key) != _check) SafeGuard.ReportBroken();
                return BitConverter.Int64BitsToDouble(unchecked((long)v));
            }
        }

        bool ISafeValue.IsIntact => SafeGuard.Mix(_hidden ^ SafeGuard.Wide(_key), _key) == _check;
        object ISafeValue.Boxed => Value;

        public static implicit operator double(SafeDouble v) => v.Value;
        public static implicit operator SafeDouble(double v) => new SafeDouble(v);

        public bool Equals(SafeDouble other) => Value.Equals(other.Value);
        public override bool Equals(object obj) => obj is SafeDouble o ? Equals(o) : obj is double d && Value.Equals(d);
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(SafeDouble other) => Value.CompareTo(other.Value);
        public int CompareTo(object obj) => obj is SafeDouble o ? CompareTo(o) : Value.CompareTo(obj);
        public override string ToString() => Value.ToString();
        public string ToString(string format) => Value.ToString(format);
        public string ToString(string format, IFormatProvider provider) => Value.ToString(format, provider);
    }

    /// <summary>
    /// 메모리 조작을 막는 <c>bool</c> 입니다. <c>bool</c> 자리에 그대로 쓰면 됩니다.
    /// </summary>
    [Serializable, JsonConverter(typeof(SafeValueConverter))]
    public struct SafeBool : IEquatable<SafeBool>, IComparable<SafeBool>, IComparable, ISafeValue
    {
        private uint _hidden, _key, _check;

        public SafeBool(bool value)
        {
            var bits = value ? 1u : 0u;
            _key = SafeGuard.NextKey();
            _hidden = bits ^ _key;
            _check = SafeGuard.Mix(bits, _key);
        }

        public bool Value
        {
            get
            {
                var v = _hidden ^ _key;
                if (SafeGuard.Mix(v, _key) != _check) SafeGuard.ReportBroken();
                return v != 0;
            }
        }

        bool ISafeValue.IsIntact => SafeGuard.Mix(_hidden ^ _key, _key) == _check;
        object ISafeValue.Boxed => Value;

        public static implicit operator bool(SafeBool v) => v.Value;
        public static implicit operator SafeBool(bool v) => new SafeBool(v);

        public bool Equals(SafeBool other) => Value == other.Value;
        public override bool Equals(object obj) => obj is SafeBool o ? Equals(o) : obj is bool b && Value == b;
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(SafeBool other) => Value.CompareTo(other.Value);
        public int CompareTo(object obj) => obj is SafeBool o ? CompareTo(o) : Value.CompareTo(obj);
        public override string ToString() => Value.ToString();
    }

    /// <summary>보호 값을 보통 숫자·참거짓과 같은 JSON 으로 쓰고 읽습니다.</summary>
    internal sealed class SafeValueConverter : JsonConverter
    {
        public override bool CanConvert(Type type) => typeof(ISafeValue).IsAssignableFrom(Nullable.GetUnderlyingType(type) ?? type);

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            switch (value)
            {
                case SafeInt i: writer.WriteValue(i.Value); break;
                case SafeLong l: writer.WriteValue(l.Value); break;
                case SafeFloat f: writer.WriteValue(f.Value); break;
                case SafeDouble d: writer.WriteValue(d.Value); break;
                case SafeBool b: writer.WriteValue(b.Value); break;
                default: writer.WriteNull(); break;
            }
        }

        public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer)
        {
            var target = Nullable.GetUnderlyingType(type);
            if (reader.TokenType == JsonToken.Null)
            {
                if (target != null) return null;
                throw new JsonSerializationException("Cannot convert null value to " + type.Name + ". Path '" + reader.Path + "'.");
            }

            try { return FromPlain(target ?? type, reader.Value); }
            catch (Exception e) when (!(e is JsonException))
            {
                throw new JsonSerializationException("Cannot convert '" + reader.Value + "' to " + type.Name + ". Path '" + reader.Path + "'.", e);
            }
        }

        internal static bool IsSafe(Type type) => type.IsValueType && typeof(ISafeValue).IsAssignableFrom(type);

        /// <summary>보호 값 타입이면 안에 든 보통 타입(<c>SafeInt</c> → <c>int</c>), 아니면 그대로.</summary>
        internal static Type PlainTypeOf(Type type)
        {
            if (type == typeof(SafeInt)) return typeof(int);
            if (type == typeof(SafeLong)) return typeof(long);
            if (type == typeof(SafeFloat)) return typeof(float);
            if (type == typeof(SafeDouble)) return typeof(double);
            if (type == typeof(SafeBool)) return typeof(bool);
            return type;
        }

        /// <summary>보통 숫자·참거짓을 보호 값으로 바꿉니다.</summary>
        // 보통 double 칸이 JSON 판독기에서 읽는 것과 같은 값(글자를 다시 읽기)이 나오게 한다. (double) 변환은 끝자리를 버려 값이 달라진다.
        // double 범위를 넘으면 유니티 Mono 는 예외를 낼 수 있어 무한대로 맞춘다.
        private static double ParseBig(System.Numerics.BigInteger big, CultureInfo c) =>
            double.TryParse(big.ToString(c), NumberStyles.Float, c, out var d) ? d : big.Sign > 0 ? double.PositiveInfinity : double.NegativeInfinity;

        internal static object FromPlain(Type type, object value)
        {
            var c = CultureInfo.InvariantCulture;
            // long 을 넘는 정수는 JSON 판독기가 BigInteger 로 준다. 이 타입은 Convert 가 받지 않는다.
            if (value is System.Numerics.BigInteger big) value = type == typeof(SafeFloat) || type == typeof(SafeDouble) ? ParseBig(big, c) : throw new OverflowException();
            if (type == typeof(SafeInt)) return new SafeInt(Convert.ToInt32(value, c));
            if (type == typeof(SafeLong)) return new SafeLong(Convert.ToInt64(value, c));
            if (type == typeof(SafeFloat)) return new SafeFloat(Convert.ToSingle(value, c));
            if (type == typeof(SafeDouble)) return new SafeDouble(Convert.ToDouble(value, c));
            if (type == typeof(SafeBool)) return new SafeBool(Convert.ToBoolean(value, c));
            throw new NotSupportedException(type.Name);
        }
    }
}
