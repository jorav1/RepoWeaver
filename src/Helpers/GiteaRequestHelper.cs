using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Data.Entities;


namespace RepoWeaver.Helpers;
public static class GiteaRequestHelper
{

    public static Dictionary<string,string> GetQueryParameters(List<IssueFilterEntity> filterEntities)
    {
         var queryParams = new Dictionary<string, string>();

            foreach (var filter in filterEntities.Where(f => f.Enabled))
            {
                if (string.IsNullOrWhiteSpace(filter.FilterExpression))
                    continue;

                var parts = filter.FilterExpression.Split('=', 2);
                if (parts.Length == 2)
                {
                    var key = parts[0].Trim().ToLower();
                    var value = parts[1].Trim();

                    switch (key)
                    {
                        case "state":
                            queryParams[key] = value;
                            break;
                        case "labels":
                            if (queryParams.ContainsKey(key))
                                queryParams[key] += "," + value;
                            else
                                queryParams[key] = value;
                            break;
                        case "q":
                            queryParams[key] = value;
                            break;
                        case "type":
                            queryParams[key] = value;
                            break;
                        case "milestones":
                            if (queryParams.ContainsKey(key))
                                queryParams[key] += "," + value;
                            else
                                queryParams[key] = value;
                            break;
                        case "since":
                            queryParams[key] = value;
                            break;
                        case "before":
                            queryParams[key] = value;
                            break;
                        case "created_by":
                            queryParams[key] = value;
                            break;
                        case "assigned_by":
                            queryParams[key] = value;
                            break;
                        case "mentioned_by":
                            queryParams[key] = value;
                            break;
                        case "page":
                            queryParams[key] = value;
                            break;
                        case "limit":
                            queryParams[key] = value;
                            break;
                    }
                }
            }
            return queryParams;
    }

}