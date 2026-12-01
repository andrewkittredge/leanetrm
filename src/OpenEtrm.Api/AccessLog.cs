namespace OpenEtrm.Api;

// What an access administrator is told when the access log (D504) refuses a period or a page.
static class AccessLog
{
    internal static string Refusal(string code)=>code switch
    {
        "access_log_zone"=>"Choose a time zone the database knows, named exactly as it names it.",
        "access_log_range"=>"Enter a first day on or before the last day, each written yyyy-MM-dd, at most 366 days apart.",
        _=>"Read the access log again from its first page."
    };
}
