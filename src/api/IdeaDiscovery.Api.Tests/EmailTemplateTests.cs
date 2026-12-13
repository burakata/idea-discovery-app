using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Mail;

namespace IdeaDiscovery.Api.Tests;

// The email texts live in Mail/Templates. These tests pin the exact words and
// the rule that every supported language has every template.
public sealed class EmailTemplateTests
{
    private const string Link = "https://example.test/sign-in#token";

    [Fact]
    public void Plain_emails_give_the_personal_invitation_and_distinct_link_and_code_instructions()
    {
        Assert.Equal(
            ("Your sign-in link for Idea Discovery Rooms",
             "Welcome back\n\n"
             + "Use your personal link to sign in to Idea Discovery Rooms. It works once and expires in 30 minutes.\n\n"
             + "Sign in\nhttps://example.test/sign-in#token\n\n"
             + "Or enter this code on the sign-in page within 10 minutes.\n\n"
             + "001234\n\n"
             + "You can use either the link or the code once. If you asked more than once, only the newest email works.\n\n"
             + "Please don’t share this email. Anyone with the link or code can sign in as you.\n\n"
             + "If you didn’t request this, you can ignore this email.\n"),
            Plain(Render.SignIn("en")));
        Assert.Equal(
            ("Idea Discovery Rooms giriş bağlantınız",
             "Tekrar hoş geldiniz\n\n"
             + "Idea Discovery Rooms’a giriş yapmak için size özel bağlantıyı kullanın. Bağlantı yalnızca bir kez çalışır ve 30 dakika sonra geçerliliğini yitirir.\n\n"
             + "Giriş yap\nhttps://example.test/sign-in#token\n\n"
             + "Dilerseniz 10 dakika içinde bu kodu giriş sayfasına yazabilirsiniz.\n\n"
             + "001234\n\n"
             + "Bağlantı veya kodla yalnızca bir kez giriş yapabilirsiniz. Birden fazla istekte bulunduysanız yalnızca son e-posta geçerlidir.\n\n"
             + "Lütfen bu e-postayı paylaşmayın. Bağlantıyı veya kodu bilen herkes sizin adınıza giriş yapabilir.\n\n"
             + "Bu e-postayı siz istemediyseniz yok sayabilirsiniz.\n"),
            Plain(Render.SignIn("tr")));
        Assert.Equal(
            ("Burak invited you to discuss your business idea",
             "Hi Ayse,\n\n"
             + "I’ve created a private space for \"Corner Shop\" where we can explore your business idea together.\n\n"
             + "You can share your thoughts, answer a few questions and review our progress whenever it suits you.\n\n"
             + "Burak\n\n"
             + "Open my project\nhttps://example.test/sign-in#token\n\n"
             + "There’s no password to create and nothing to install.\n\n"
             + "Your personal invitation works once and expires in 7 days. Please don’t forward it. Anyone with the link can sign in as you.\n\n"
             + "If you weren’t expecting this invitation, you can ignore this email.\n"),
            Plain(Render.Invitation("en")));
        Assert.Equal(
            ("Burak sizi iş fikrinizi konuşmaya davet etti",
             "Merhaba Ayse,\n\n"
             + "İş fikrinizi birlikte değerlendirebilmemiz için \"Corner Shop\" projesine özel bir alan oluşturdum.\n\n"
             + "Size uygun bir zamanda düşüncelerinizi paylaşabilir, birkaç soruyu yanıtlayabilir ve ne kadar ilerlediğimize göz atabilirsiniz.\n\n"
             + "Burak\n\n"
             + "Projemi aç\nhttps://example.test/sign-in#token\n\n"
             + "Şifre oluşturmanıza veya bir şey yüklemenize gerek yok.\n\n"
             + "Bu davet size özel. Bağlantı yalnızca bir kez çalışır ve 7 gün sonra geçerliliğini yitirir. Lütfen bu e-postayı paylaşmayın. Bağlantıyı açan herkes sizin adınıza giriş yapabilir.\n\n"
             + "Bu daveti beklemiyorsanız bu e-postayı yok sayabilirsiniz.\n"),
            Plain(Render.Invitation("tr")));
        Assert.Equal(
            ("Burak added you to a project on Idea Discovery Rooms",
             "Hi Ayse,\n\n"
             + "Burak has added you to \"Corner Shop\". You can now join the discussion and see what’s in the shared summary.\n\n"
             + "Open my project\nhttps://example.test/sign-in#token\n\n"
             + "Your personal link works once and expires in 30 minutes. After that, you can ask for a new link on the sign-in page.\n\n"
             + "Please don’t forward this email. Anyone with the link can sign in as you.\n"),
            Plain(Render.Added("en")));
        Assert.Equal(
            ("Burak sizi Idea Discovery Rooms’ta bir projeye ekledi",
             "Merhaba Ayse,\n\n"
             + "Burak sizi \"Corner Shop\" projesine ekledi. Artık sohbete katılabilir ve ortak özeti inceleyebilirsiniz.\n\n"
             + "Projemi aç\nhttps://example.test/sign-in#token\n\n"
             + "Size özel bu bağlantı yalnızca bir kez çalışır ve 30 dakika sonra geçerliliğini yitirir. Süresi dolarsa giriş sayfasından yeni bir bağlantı isteyebilirsiniz.\n\n"
             + "Lütfen bu e-postayı paylaşmayın. Bağlantıyı açan herkes sizin adınıza giriş yapabilir.\n"),
            Plain(Render.Added("tr")));
    }

    [Fact]
    public void The_link_only_sign_in_email_offers_no_code()
    {
        var en = Templates.RenderSignIn("en", Link, null);
        Assert.Equal(
            ("Your sign-in link for Idea Discovery Rooms",
             "Welcome back\n\n"
             + "Use your personal link to sign in to Idea Discovery Rooms. It works once and expires in 30 minutes.\n\n"
             + "Sign in\nhttps://example.test/sign-in#token\n\n"
             + "Do not forward this email: anyone who opens the link can sign in as you. If you asked more than once, only the newest link works.\n\n"
             + "If you didn’t request this, you can ignore this email.\n"),
            Plain(en));
        var tr = Templates.RenderSignIn("tr", Link, null);
        Assert.Equal(
            ("Idea Discovery Rooms giriş bağlantınız",
             "Tekrar hoş geldiniz\n\n"
             + "Idea Discovery Rooms’a giriş yapmak için size özel bağlantıyı kullanın. Bağlantı yalnızca bir kez çalışır ve 30 dakika sonra geçerliliğini yitirir.\n\n"
             + "Giriş yap\nhttps://example.test/sign-in#token\n\n"
             + "Bu e-postayı kimseyle paylaşmayın: bağlantıyı açan herkes sizin adınıza giriş yapabilir. Birden fazla kez istediyseniz yalnızca en son bağlantı çalışır.\n\n"
             + "Bu e-postayı siz istemediyseniz yok sayabilirsiniz.\n"),
            Plain(tr));
        Assert.All(new[] { en, tr }, mail => Assert.Contains($"href=\"{Link}\"", mail.Body.Html));
    }

    private static (string, string) Plain((string Subject, EmailBody Body) mail) => (mail.Subject, mail.Body.Text);

    private static readonly EmailTemplates Templates = EmailTemplates.LoadFromBuildOutput();

    private static class Render
    {
        public static (string Subject, EmailBody Body) SignIn(string language) => Templates.RenderSignIn(language, Link, "001234");
        public static (string Subject, EmailBody Body) Invitation(string language) =>
            Templates.RenderInvitation(language, "Ayse", "Burak", "Corner Shop", Link);
        public static (string Subject, EmailBody Body) Added(string language) =>
            Templates.RenderAdded(language, "Ayse", "Burak", "Corner Shop", Link);
    }

    [Theory]
    [InlineData("en", "Sign in", "Open my project", "10 minutes", "30 minutes")]
    [InlineData("tr", "Giriş yap", "Projemi aç", "10 dakika", "30 dakika")]
    public void Html_keeps_the_same_link_and_only_sign_in_has_a_code(
        string language, string signIn, string open, string codeLifetime, string linkLifetime)
    {
        var login = Render.SignIn(language);
        Assert.Contains(">001234<", login.Body.Html);
        Assert.Contains(codeLifetime, login.Body.Html);
        Assert.Contains(linkLifetime, login.Body.Html);
        Assert.Contains($">{signIn}</a>", System.Net.WebUtility.HtmlDecode(login.Body.Html));
        Assert.DoesNotContain("001234", login.Subject);
        Assert.DoesNotContain("001234", login.Body.ToString());
        foreach (var mail in new[] { Render.Invitation(language), Render.Added(language) })
        {
            Assert.Contains($">{open}</a>", System.Net.WebUtility.HtmlDecode(mail.Body.Html));
            Assert.Contains("Ayse", mail.Body.Html);
            Assert.Contains("Burak", mail.Body.Html);
            Assert.Contains("Corner Shop", mail.Body.Html);
            Assert.DoesNotContain("001234", mail.Body.Html);
        }

        foreach (var (subject, body) in new[] { login, Render.Invitation(language), Render.Added(language) })
        {
            Assert.DoesNotContain(Link, subject);
            Assert.Contains($"lang=\"{language}\"", body.Html);
            Assert.Contains($"href=\"{Link}\"", body.Html);
            Assert.DoesNotContain("<img", body.Html);
        }
    }

    [Fact]
    public void Only_the_server_link_becomes_a_button_even_with_markup_in_project_data()
    {
        var (subject, body) = Templates.RenderInvitation("en", "<img>", "A & B\r\nC", "{code}<a>", Link + "&next=project");
        Assert.DoesNotContain("\n", subject);
        Assert.Contains("<img>", body.Text);
        Assert.DoesNotContain("<img>", body.Html);
        Assert.Contains("&lt;img&gt;", body.Html);
        Assert.Contains("A &amp; B", body.Html);
        Assert.Contains("{code}&lt;a&gt;", body.Html);
        Assert.Contains($"href=\"{Link}&amp;next=project\"", body.Html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body.Html, "<a "));
    }

    private static string TemplateDirectory => Path.Combine(AppContext.BaseDirectory, "Mail", "Templates");

    private static readonly System.Text.RegularExpressions.Regex Placeholder = new(@"\{(\w+)\}");

    public static IEnumerable<object[]> EveryTemplate() =>
        from name in EmailTemplates.Names
        from language in Languages.All
        select new object[] { name, language };

    [Theory]
    [MemberData(nameof(EveryTemplate))]
    public void Every_template_exists_for_every_supported_language_with_the_english_placeholders(string name, string language)
    {
        var path = Path.Combine(TemplateDirectory, $"{name}.{language}.txt");
        Assert.True(File.Exists(path), $"Missing template {path}");
        var english = Path.Combine(TemplateDirectory, $"{name}.{Languages.Default}.txt");
        Assert.Equal(PlaceholdersIn(english), PlaceholdersIn(path));
    }

    private static string[] PlaceholdersIn(string path) =>
        Placeholder.Matches(File.ReadAllText(path)).Select(m => m.Groups[1].Value).Distinct().Order().ToArray();

    [Fact]
    public void An_unsupported_language_gets_the_english_email()
    {
        Assert.Equal(Render.SignIn("en"), Render.SignIn("fr"));
        Assert.Equal(Render.Invitation("en"), Render.Invitation("xx"));
        Assert.Equal(Render.Added("en"), Render.Added(""));
        Assert.Equal(Render.Added("en"), Templates.RenderAdded(null, "Ayse", "Burak", "Corner Shop", Link));
    }

    [Fact]
    public void A_value_with_braces_is_not_filled_in_again()
    {
        var (_, body) = Templates.RenderInvitation("en", "{link}", "Burak", "Shop {name}", Link);
        Assert.Contains("Hi {link},", body.Text);
        Assert.Contains("Hi {link},", body.Html);
        Assert.Contains("\"Shop {name}\"", body.Text);
    }

    // A temporary copy of the templates, for the startup check.
    private static string CopyTemplates()
    {
        var dir = Path.Combine(Path.GetTempPath(), "templates-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        foreach (var file in Directory.GetFiles(TemplateDirectory, "*.txt"))
            File.Copy(file, Path.Combine(dir, Path.GetFileName(file)));
        return dir;
    }

    [Fact]
    public void Startup_refuses_a_missing_template_and_says_which()
    {
        var dir = CopyTemplates();
        try
        {
            File.Delete(Path.Combine(dir, "added.tr.txt"));
            var error = Assert.Throws<InvalidOperationException>(() => new EmailTemplates(dir));
            Assert.Contains("\"added\"", error.Message);
            Assert.Contains("\"tr\"", error.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Startup_refuses_a_template_whose_placeholders_differ_from_english()
    {
        var dir = CopyTemplates();
        try
        {
            var path = Path.Combine(dir, "sign-in.tr.txt");
            File.WriteAllText(path, File.ReadAllText(path).Replace("{minutes}", "{minuts}"));
            var error = Assert.Throws<InvalidOperationException>(() => new EmailTemplates(dir));
            Assert.Contains("sign-in", error.Message);
            Assert.Contains("{minutes}", error.Message);
            Assert.Contains("{minuts}", error.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Project_title_and_intro_pick_the_language_and_fall_back_to_english()
    {
        var project = new Project { TitleEn = "Shop", TitleTr = "Dukkan", IntroEn = "About", IntroTr = "Hakkinda" };
        Assert.Equal(("Shop", "About"), (project.Title("en"), project.Intro("en")));
        Assert.Equal(("Dukkan", "Hakkinda"), (project.Title("tr"), project.Intro("tr")));
        Assert.Equal(("Shop", "About"), (project.Title("fr"), project.Intro(null)));
    }

    // Project.Title and Intro return the Turkish column for any language that is not the default.
    [Fact]
    public void Project_texts_still_fit_the_two_columns()
    {
        Assert.True(Languages.All.SequenceEqual(["en", "tr"]),
            "Add a per-language translations table for project texts before adding a language "
            + "(decisions: F24): Project.Title and Project.Intro only know the TitleEn/TitleTr pair.");
    }

    [Fact]
    public void Languages_knows_the_supported_codes_and_falls_back()
    {
        Assert.True(Languages.IsSupported("en"));
        Assert.True(Languages.IsSupported("tr"));
        Assert.False(Languages.IsSupported("EN"));
        Assert.False(Languages.IsSupported(null));
        Assert.Equal("tr", Languages.Resolve("tr"));
        Assert.Equal(Languages.Default, Languages.Resolve("fr"));
        Assert.Equal(Languages.Default, Languages.Resolve(null));
    }
}
