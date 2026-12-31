using System;
using System.Linq;

namespace TownOfHostZero;

public static class EnumHelper
{
    /// <summary>
    /// enumのすべての値を取得します
    /// </summary>
    /// <typeparam name="T">取得したいenumの型</typeparam>
    /// <returns>Tのすべての値</returns>
    public static T[] GetAllValues<T>() where T : Enum => Enum.GetValues(typeof(T)) as T[];
    /// <summary>
    /// enumのすべての名前を取得します
    /// </summary>
    /// <typeparam name="T">取得したいenumの型</typeparam>
    /// <returns>Tのすべての値の名前</returns>
    public static string[] GetAllNames<T>() where T : Enum => Enum.GetNames(typeof(T));
    /// <summary>
    /// EnumのminInclusiveより大きくmaxExclusive未満の値を取得します
    /// (min, maxは含みません)
    /// </summary>
    /// <typeparam name="TEnum"></typeparam>
    /// <param name="minInclusive"></param>
    /// <param name="maxExclusive"></param>
    /// <returns></returns>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    public static TEnum GetRandomEnumInRange<TEnum>(TEnum minInclusive, TEnum maxExclusive)
    where TEnum : struct, Enum
    {
        int min = Convert.ToInt32(minInclusive);
        int max = Convert.ToInt32(maxExclusive);

        var candidates = Enum.GetValues(typeof(TEnum))
            .Cast<TEnum>()
            .Where(v =>
            {
                int val = Convert.ToInt32(v);
                return val > min && val < max;
            })
            .ToArray();

        if (candidates.Length == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), "指定範囲に該当するEnum値がありません。");
        }

        var rd = IRandom.Instance;
        return candidates[rd.Next(0, candidates.Length)];
    }
}
