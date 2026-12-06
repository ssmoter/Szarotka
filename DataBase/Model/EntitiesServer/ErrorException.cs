using DataBase.Model.SourceGenerator;

using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DataBase.Model.EntitiesServer
{
    public class ErrorException(string? error, string message) : AotSafeException(message)
    {
        public string Error { get; } = error is not null ? error : "";
        public override string Message { get; } = message;

    }

    public interface IValidationException
    {
        IList<ValidationException.Valid> ValidationErrors { get; }

        void AddError(string message, EnumsList.Validation valid);
        void AddError(ValidationException.Valid valid);
        string GetError();
        void Throw();
    }

    public class ValidationException : AotSafeException, IValidationException
    {

        public IList<Valid> ValidationErrors { get; private set; } = [];

        public void AddError(Valid valid)
        {
            ValidationErrors ??= [];
            ValidationErrors.Add(valid);
        }
        public void AddError(string message, EnumsList.Validation valid)
        {
            ValidationErrors ??= [];
            ValidationErrors.Add(new Valid(message, valid));
        }
        public string GetError()
        {
            string json = JsonSerializer.Serialize([.. ValidationErrors], SzarotkaJsonSerializerContext.Default.ValidArray);
            return json;
        }
        public void Throw()
        {
            if (ValidationErrors?.Count > 0)
            {
                throw this;
            }
        }


        public ValidationException()
        { }

        public class Valid
        {
            public string Message { get; set; } = "";
            public EnumsList.Validation Validation { get; set; }
            public Valid(string message, EnumsList.Validation valid)
            {
                Message = message;
                Validation = valid;
            }
            public Valid()
            { }

        }
    }
    public static class ValidationExceptionExtension
    {
        public static void Throw(this ValidationException valid)
        {
            if (valid?.ValidationErrors?.Count > 0)
            {
                throw valid;
            }
        }
    }


    public class ValidationExceptionClient : AotSafeException
    {
        public string Type { get; set; } = "";
        public string Title { get; set; } = "";
        public int Status { get; set; }
        public string Instance { get; set; } = "";
        public string TraceId { get; set; } = "";
        public string RequestId { get; set; } = "";
        public string Detail { get; set; } = "";

        public ValidationException.Valid[] ValidationErrors { get; set; } = [];

        // Pomocniczy model tylko na potrzeby serializacji JSON (nie dziedziczy po Exception)
        public class Dto
        {
            public string Type { get; set; } = "";
            public string Title { get; set; } = "";
            public int Status { get; set; }
            public string Instance { get; set; } = "";
            public string TraceId { get; set; } = "";
            public string RequestId { get; set; } = "";
            public string Detail { get; set; } = "";
        }

        public static Exception ThrowValidationException(string json)
        {
            try
            {
                var dto = JsonSerializer.Deserialize(json, SzarotkaJsonSerializerContext.Default.Dto);
                if (dto is not null)
                {
                    var errors = JsonSerializer.Deserialize(dto.Detail, SzarotkaJsonSerializerContext.Default.ValidArray);
                    return new ValidationExceptionClient
                    {
                        Type = dto.Type,
                        Title = dto.Title,
                        Status = dto.Status,
                        Instance = dto.Instance,
                        TraceId = dto.TraceId,
                        RequestId = dto.RequestId,
                        Detail = dto.Detail,
                        ValidationErrors = errors ?? []
                    };
                }
            }
            catch (Exception)
            { }
            return new Exception(json);
        }
    }










    public abstract class AotSafeException : Exception
    {
        protected AotSafeException() { }
        protected AotSafeException(string? message) : base(message) { }

        [JsonIgnore]
        public new MethodBase? TargetSite => null;

        [JsonIgnore]
        public new Exception? InnerException => null;

        [JsonIgnore]
        public override IDictionary Data => new Dictionary<object, object>();
    }
}
