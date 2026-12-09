using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CinemaNetwork.Services;

/// <summary>
/// Дробные числа (рейтинг, суммы) принимаются и с точкой, и с запятой.
/// Браузер в поле type="number" всегда отправляет точку, а русская культура ожидает запятую.
/// </summary>
public class InvariantNumberBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var t = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return t == typeof(double) || t == typeof(decimal) ? new Binder(t) : null;
    }

    class Binder : IModelBinder
    {
        readonly Type type;
        public Binder(Type type) => this.type = type;

        public Task BindModelAsync(ModelBindingContext ctx)
        {
            var value = ctx.ValueProvider.GetValue(ctx.ModelName);
            if (value == ValueProviderResult.None) return Task.CompletedTask;
            ctx.ModelState.SetModelValue(ctx.ModelName, value);
            var s = value.FirstValue?.Trim().Replace(" ", "").Replace(',', '.');
            if (string.IsNullOrEmpty(s))
            {
                if (Nullable.GetUnderlyingType(ctx.ModelType) != null) ctx.Result = ModelBindingResult.Success(null);
                return Task.CompletedTask;
            }
            bool ok;
            object? result;
            if (type == typeof(double)) { ok = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d); result = d; }
            else { ok = decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var m); result = m; }
            if (ok) ctx.Result = ModelBindingResult.Success(result);
            else ctx.ModelState.TryAddModelError(ctx.ModelName, "Введите число");
            return Task.CompletedTask;
        }
    }
}

/// <summary>
/// Пустое поле формы для обязательной строки (string без «?») приходит как "", а не null.
/// Иначе код вида SeatKeys.Split(...) падает с NullReferenceException, если поле очищено.
/// Необязательные строки (string?) по-прежнему получают null.
/// </summary>
public class EmptyStringMetadataProvider : Microsoft.AspNetCore.Mvc.ModelBinding.Metadata.IDisplayMetadataProvider
{
    static readonly System.Reflection.NullabilityInfoContext Nullability = new();

    public void CreateDisplayMetadata(Microsoft.AspNetCore.Mvc.ModelBinding.Metadata.DisplayMetadataProviderContext context)
    {
        if (context.Key.ModelType != typeof(string)) return;
        System.Reflection.NullabilityInfo? info = null;
        lock (Nullability)
        {
            if (context.Key.PropertyInfo is { } prop) info = Nullability.Create(prop);
            else if (context.Key.ParameterInfo is { } par) info = Nullability.Create(par);
        }
        if (info?.WriteState == System.Reflection.NullabilityState.NotNull)
            context.DisplayMetadata.ConvertEmptyStringToNull = false;
    }
}

/// <summary>
/// Даты вне 1900–2100 годов (01.01.0001, 9999 год и т.п.) считаются ошибкой ввода:
/// необязательная дата становится пустой (страница берёт значение по умолчанию),
/// обязательная — даёт понятную ошибку «Неверная дата» вместо падения при расчётах (AddDays).
/// </summary>
public class SaneDateBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var t = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        if (t != typeof(DateTime)) return null;
        var logger = context.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>();
        return new Binder(new Microsoft.AspNetCore.Mvc.ModelBinding.Binders.SimpleTypeModelBinder(context.Metadata.ModelType, logger),
                          Nullable.GetUnderlyingType(context.Metadata.ModelType) != null);
    }

    class Binder : IModelBinder
    {
        readonly IModelBinder inner; readonly bool nullable;
        public Binder(IModelBinder inner, bool nullable) { this.inner = inner; this.nullable = nullable; }

        public async Task BindModelAsync(ModelBindingContext ctx)
        {
            await inner.BindModelAsync(ctx);
            if (ctx.Result.IsModelSet && ctx.Result.Model is DateTime d && (d.Year < 1900 || d.Year > 2100))
            {
                if (nullable) ctx.Result = ModelBindingResult.Success(null);
                else
                {
                    ctx.ModelState.TryAddModelError(ctx.ModelName, "Неверная дата");
                    ctx.Result = ModelBindingResult.Failed();
                }
            }
        }
    }
}
