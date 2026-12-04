namespace Core.WebApi.Http;

public class PreconditionRequiredException(string message): Exception(message);
