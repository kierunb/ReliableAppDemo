using Microsoft.AspNetCore.Mvc;

namespace Relecloud.Web.CallCenter.Controllers
{
    public class HomeController : Controller
    {
        private static readonly Dictionary<string, string> ErrorMessages = new()
        {
            ["auth"] = "Authentication failed. Please sign in again.",
            ["forbidden"] = "You do not have permission to access this resource.",
            ["notfound"] = "The requested resource was not found.",
            ["unavailable"] = "The service is temporarily unavailable. Please try again later.",
        };

        private readonly IConfiguration _config;

        public HomeController(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Error(string errorCode)
        {
            if (!string.IsNullOrEmpty(errorCode) && ErrorMessages.TryGetValue(errorCode, out var message))
            {
                ViewBag.Message = message;
            }

            return View();
        }
    }
}