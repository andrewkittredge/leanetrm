namespace OpenEtrm.Api;

// What an access administrator is told when the access log (D504) refuses a period or a page, or an access review
// (D505) is refused.
static class AccessLog
{
    internal static string Refusal(string code)=>code switch
    {
        "access_log_zone"=>"Choose a time zone the database knows, named exactly as it names it.",
        "access_log_range"=>"Enter a first day on or before the last day, each written yyyy-MM-dd, at most 366 days apart.",
        "access_review_input"=>"Confirm the accounts as listed, with a note of at most 500 characters on one line.",
        "access_review_stale"=>"Access changed since you read it. Refresh accounts, check them again and confirm.",
        "access_review_conflict"=>"This request identity already recorded a different review. Refresh accounts before confirming again.",
        "access_review_not_found"=>"No such review in this workspace. Refresh accounts.",
        _=>"Read the access log again from its first page."
    };
}
