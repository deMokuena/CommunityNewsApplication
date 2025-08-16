using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;

namespace CommunityNewsApp
{
    // Interfaces
    public interface INewsItem
    {
        string Title { get; set; }
        string Content { get; set; }
        DateTime PublishDate { get; set; }
        string Author { get; set; }
        NewsCategory Category { get; set; }
        bool IsApproved { get; set; }

        void ValidateContent();
        void ModerateContent(ContentModerator moderator);
    }

    public interface IModeratable
    {
        bool IsApproved { get; set; }
        void ModerateContent(ContentModerator moderator);
    }

    // Enums
    public enum NewsCategory
    {
        Politics,
        Weather,
        Sports,
        Community,
        Technology,
        Health
    }

    // Exceptions
    public class InvalidContentException : Exception
    {
        public InvalidContentException(string message) : base(message) { }
    }

    public class HateSpeechDetectedException : InvalidContentException
    {
        public HateSpeechDetectedException() : base("Content contains prohibited hate speech") { }
    }

    // Base News Item
    public abstract class NewsItemBase : INewsItem, IModeratable
    {
        public string Title { get; set; }
        public string Content { get; set; }
        public DateTime PublishDate { get; set; }
        public string Author { get; set; }
        public NewsCategory Category { get; set; }
        public bool IsApproved { get; set; }
        public int ViewCount { get; private set; }

        protected NewsItemBase(string title, string content, string author, NewsCategory category)
        {
            Title = SecurityHelper.SanitizeInput(title);
            Content = SecurityHelper.SanitizeInput(content);
            Author = author;
            Category = category;
            PublishDate = DateTime.Now;
            IsApproved = false;
        }

        public virtual void ValidateContent()
        {
            if (string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Content))
                throw new InvalidContentException("Title and content cannot be empty");

            if (ContainsHateSpeech())
                throw new HateSpeechDetectedException();
        }

        protected virtual bool ContainsHateSpeech()
        {
            var prohibitedTerms = new List<string> { "hate", "violence", "discrimination" };
            return prohibitedTerms.Any(term => Content.ToLower().Contains(term));
        }

        public virtual void ModerateContent(ContentModerator moderator)
        {
            moderator.Review(this);
        }

        public void IncrementViewCount() => ViewCount++;
    }

    // Concrete News Item
    public class CommunityNewsItem : NewsItemBase
    {
        public string Location { get; set; }
        public List<string> Tags { get; set; }

        public CommunityNewsItem(string title, string content, string author,
                              NewsCategory category, string location)
            : base(title, content, author, category)
        {
            Location = location;
            Tags = new List<string>();
        }

        public override void ValidateContent()
        {
            base.ValidateContent();
            if (string.IsNullOrWhiteSpace(Location))
                throw new InvalidContentException("Community news must have a location");
        }
    }

    // Moderator
    public class ContentModerator
    {
        public void Review(INewsItem item)
        {
            try
            {
                item.ValidateContent();
                item.IsApproved = true;
                Console.WriteLine($"Approved: {item.Title}");
            }
            catch (InvalidContentException ex)
            {
                Console.WriteLine($"Rejected: {ex.Message}");
                item.IsApproved = false;
            }
        }
    }

    // News Manager
    public class NewsManager
    {
        private readonly List<INewsItem> _newsItems = new List<INewsItem>();
        private readonly ContentModerator _moderator = new ContentModerator();

        public event Action<INewsItem> NewsPublished;

        public void AddNewsItem(INewsItem newsItem)
        {
            new Thread(() => {
                newsItem.ModerateContent(_moderator);
                if (newsItem.IsApproved)
                {
                    lock (_newsItems)
                    {
                        _newsItems.Add(newsItem);
                    }
                    NewsPublished?.Invoke(newsItem);
                }
            }).Start();
        }

        public List<INewsItem> GetApprovedNews(NewsCategory? category = null)
        {
            lock (_newsItems)
            {
                return _newsItems
                    .Where(item => item.IsApproved &&
                                 (category == null || item.Category == category))
                    .OrderByDescending(item => item.PublishDate)
                    .ToList();
            }
        }
    }

    // Security
    public static class SecurityHelper
    {
        public static string SanitizeInput(string input)
        {
            return System.Web.HttpUtility.HtmlEncode(input);
        }

        public static string HashPassword(string password)
        {
            using var deriveBytes = new Rfc2898DeriveBytes(password, 16, 10000);
            byte[] hash = deriveBytes.GetBytes(20);
            byte[] salt = deriveBytes.Salt;
            return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
        }

        public static bool VerifyPassword(string enteredPassword, string storedHash)
        {
            var parts = storedHash.Split(':');
            var salt = Convert.FromBase64String(parts[0]);
            var hash = Convert.FromBase64String(parts[1]);

            using var deriveBytes = new Rfc2898DeriveBytes(enteredPassword, salt, 10000);
            byte[] testHash = deriveBytes.GetBytes(20);

            return testHash.SequenceEqual(hash);
        }
    }

    // Main Application
    class Program
    {
        static NewsManager newsManager = new NewsManager();
        static Dictionary<string, string> userDatabase = new Dictionary<string, string>(); // username:hashedPassword

        static void Main(string[] args)
        {
            newsManager.NewsPublished += OnNewsPublished;
            InitializeSampleData();

            while (true)
            {
                Console.Clear();
                Console.WriteLine("Community News Network");
                Console.WriteLine("1. Browse News");
                Console.WriteLine("2. Submit News");
                Console.WriteLine("3. Register");
                Console.WriteLine("4. Exit");

                switch (Console.ReadLine())
                {
                    case "1": BrowseNews(); break;
                    case "2": SubmitNews(); break;
                    case "3": RegisterUser(); break;
                    case "4": return;
                }
            }
        }

        static void OnNewsPublished(INewsItem item)
        {
            Console.WriteLine($"\nNew article published: {item.Title} ({item.Category})");
        }

        static void BrowseNews()
        {
            var categories = Enum.GetValues(typeof(NewsCategory));
            Console.WriteLine("\nSelect category:");
            for (int i = 0; i < categories.Length; i++)
            {
                Console.WriteLine($"{i + 1}. {categories.GetValue(i)}");
            }

            if (int.TryParse(Console.ReadLine(), out int choice) && choice > 0 && choice <= categories.Length)
            {
                var selectedCategory = (NewsCategory)(choice - 1);
                var news = newsManager.GetApprovedNews(selectedCategory);

                Console.WriteLine($"\n--- {selectedCategory} News ---");
                foreach (var item in news)
                {
                    Console.WriteLine($"\n{item.Title} (by {item.Author})");
                    Console.WriteLine($"Published: {item.PublishDate}");
                    Console.WriteLine(new string('-', 40));
                }
            }
            Console.WriteLine("\nPress any key to continue...");
            Console.ReadKey();
        }

        static void SubmitNews()
        {
            Console.WriteLine("\nEnter your username:");
            string author = Console.ReadLine();

            Console.WriteLine("Enter title:");
            string title = Console.ReadLine();

            Console.WriteLine("Enter content:");
            string content = Console.ReadLine();

            Console.WriteLine("Select category (1-6):");
            var categories = Enum.GetValues(typeof(NewsCategory));
            for (int i = 0; i < categories.Length; i++)
            {
                Console.WriteLine($"{i + 1}. {categories.GetValue(i)}");
            }

            if (int.TryParse(Console.ReadLine(), out int categoryChoice) &&
                categoryChoice > 0 && categoryChoice <= categories.Length)
            {
                var newsItem = new CommunityNewsItem(
                    title,
                    content,
                    author,
                    (NewsCategory)(categoryChoice - 1),
                    "Default Location" // In full app: collect from user
                );

                newsManager.AddNewsItem(newsItem);
                Console.WriteLine("Your submission is being moderated...");
            }
            else
            {
                Console.WriteLine("Invalid category selection");
            }
            Thread.Sleep(2000);
        }

        static void RegisterUser()
        {
            Console.WriteLine("\nEnter new username:");
            string username = Console.ReadLine();

            Console.WriteLine("Enter password:");
            string password = Console.ReadLine();

            if (!userDatabase.ContainsKey(username))
            {
                userDatabase.Add(username, SecurityHelper.HashPassword(password));
                Console.WriteLine("Registration successful!");
            }
            else
            {
                Console.WriteLine("Username already exists");
            }
            Thread.Sleep(1500);
        }

        static void InitializeSampleData()
        {
            // Pre-populate with some approved news
            var sampleNews = new CommunityNewsItem(
                "Community Garden Opening",
                "The new downtown garden opens Saturday with free workshops.",
                "admin",
                NewsCategory.Community,
                "Downtown"
            )
            { IsApproved = true };

            newsManager.GetType().GetField("_newsItems", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.SetValue(newsManager, new List<INewsItem> { sampleNews });

            // Add test user
            userDatabase.Add("test", SecurityHelper.HashPassword("password"));
        }
    }
}