using Microsoft.Extensions.Caching.Memory;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Enums;
using ShareSmallBiz.Portal.Infrastructure.Services;
using System;
using System.Linq;
using System.Xml.Linq;

namespace ShareSmallBiz.Portal.Infrastructure.Extensions;

public static class SitemapExtensions
{
    public static IEndpointRouteBuilder MapSitemap(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/sitemap.xml", async (
            IHttpContextAccessor httpContextAccessor,
            IMemoryCache cache,
            ILogger<Program> logger,
            ShareSmallBizUserContext dbContext,
            DiscussionProvider discussionProvider) =>
        {
            const string cacheKey = "sitemap_xml";
            if (cache.TryGetValue(cacheKey, out string sitemapXml))
            {
                logger.LogInformation("Serving cached sitemap.xml");
                return Results.Content(sitemapXml, "application/xml");
            }

            logger.LogInformation("Generating new sitemap.xml");

            var request = httpContextAccessor.HttpContext?.Request;
            var baseUrl = new UriBuilder
            {
                Scheme = request?.Scheme ?? "https",
                Host = request?.Host.Host ?? "localhost",
                Port = request?.Host.Port ?? -1
            }.Uri.ToString().TrimEnd('/');

            var urlElements = new List<XElement>();

            // The pages anyone can open. Most other routes need sign-in or are not pages.
            urlElements.AddRange(new[] { "profiles", "discussions", "documents" }.Select(page => new XElement("url",
                new XElement("loc", $"{baseUrl}/{page}"),
                new XElement("changefreq", "daily"),
                new XElement("priority", "0.8"))));

            // Add business user profiles
            await foreach (var profileUrl in GetBusinessProfileUrlsAsync(dbContext, baseUrl))
            {
                urlElements.Add(profileUrl);
            }

            // Add discussions
            var discussionUrls = await GetDiscussionUrlsAsync(discussionProvider, baseUrl);
            urlElements.AddRange(discussionUrls);

            // Add homepage if not already included
            if (!urlElements.Any(x => x.Element("loc")?.Value == baseUrl))
            {
                urlElements.Insert(0, new XElement("url",
                    new XElement("loc", baseUrl),
                    new XElement("changefreq", "daily"),
                    new XElement("priority", "1.0")));
            }

            // Search engines ignore entries outside the sitemap namespace
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            foreach (var element in urlElements.SelectMany(e => e.DescendantsAndSelf()))
                element.Name = ns + element.Name.LocalName;

            var sitemap = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                new XElement(ns + "urlset", urlElements)
            );

            sitemapXml = sitemap.ToString();
            cache.Set(cacheKey, sitemapXml, new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(TimeSpan.FromHours(1))
                .SetPriority(CacheItemPriority.High));

            return Results.Content(sitemapXml, "application/xml");
        });

        return endpoints;
    }

    private static async IAsyncEnumerable<XElement> GetBusinessProfileUrlsAsync(ShareSmallBizUserContext dbContext, string baseUrl)
    {
        var businessRoleId = await dbContext.Roles
            .Where(r => r.Name == "Business")
            .Select(r => r.Id)
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (string.IsNullOrEmpty(businessRoleId))
        {
            yield break;
        }

        var businessUsers = (await dbContext.GetApprovedUsersAsync())
            .Where(u => u.ProfileVisibility == ProfileVisibility.Public
                && dbContext.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == businessRoleId))
            .Select(u => new
            {
                u.UserName,
                u.CustomProfileUrl,
                u.Email,
                u.LastModified
            })
            .AsNoTracking()
            .AsAsyncEnumerable();

        await foreach (var user in businessUsers)
        {
            if (!string.IsNullOrWhiteSpace(user.UserName) && user.UserName.ToLower() != user.Email.ToLower())
            {
                yield return new XElement("url",
                    new XElement("loc", $"{baseUrl}/profiles/{user.CustomProfileUrl ?? user.UserName}"),
                    new XElement("lastmod", user.LastModified.ToString("yyyy-MM-dd")),
                    new XElement("changefreq", "monthly"),
                    new XElement("priority", "0.7"));
            }
        }
    }

    private static async Task<IEnumerable<XElement>> GetDiscussionUrlsAsync(DiscussionProvider discussionProvider, string baseUrl)
    {
        var discussions = await discussionProvider.GetAllDiscussionsAsync();

        return discussions.Select(discussion =>
            new XElement("url",
                new XElement("loc", $"{baseUrl}/discussions/{discussion.Id}/{discussion.Slug}"),
                new XElement("lastmod", discussion.ModifiedDate.ToString("yyyy-MM-dd") ?? DateTime.Now.ToString("yyyy-MM-dd")),
                new XElement("changefreq", "daily"),
                new XElement("priority", "0.8"))
        );
    }
}