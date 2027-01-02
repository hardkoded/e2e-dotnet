// @ts-check
import { defineConfig } from "astro/config";
import starlight from "@astrojs/starlight";
import { satteri } from "@astrojs/markdown-satteri";
import { baseLinksPlugin } from "./src/base-links.mjs";
import { siteBase, siteOrigin } from "./site.mjs";
import apiSidebar from "./src/generated/api-sidebar.json";

// https://astro.build/config
export default defineConfig({
    site: siteOrigin,
    base: siteBase,
    trailingSlash: "always",
    redirects: {
        "/features/browser": "/reference/web/",
        "/docs/bug-bash": "/docs/explore/#bug-bashes",
        "/get-started/agentic-vs-deterministic": "/get-started/core-concepts/#agentic-or-deterministic",
    },
    markdown: {
        processor: satteri({
            mdastPlugins: [baseLinksPlugin()],
        }),
    },
    integrations: [
        starlight({
            title: "E2E for .NET",
            description: "Agentic end-to-end tests for .NET. Describe a goal, drive the app, then check the result with locators.",
            logo: {
                src: "./src/assets/logo.png",
                alt: "E2E",
            },
            favicon: "/favicon.png",
            components: {
                Head: "./src/components/Head.astro",
            },
            customCss: [
                "@fontsource/inter/400.css",
                "@fontsource/inter/500.css",
                "@fontsource/inter/600.css",
                "@fontsource/inter/700.css",
                "@fontsource/dm-mono/400.css",
                "./src/styles/custom.css",
            ],
            expressiveCode: {
                themes: ["github-light", "github-dark"],
                useStarlightDarkModeSwitch: true,
                useStarlightUiThemeColors: true,
            },
            social: [
                { icon: "github", label: "GitHub", href: "https://github.com/hardkoded/e2e-dotnet" },
            ],
            editLink: {
                baseUrl: "https://github.com/hardkoded/e2e-dotnet/edit/main/docs-site/",
            },
            sidebar: [
                {
                    label: "Get started",
                    items: [
                        { label: "Introduction", slug: "docs" },
                        { label: "Quickstart", slug: "get-started" },
                        { label: "Core concepts", slug: "get-started/core-concepts" },
                        { label: "Coding agents", slug: "coding-agents" },
                    ],
                },
                {
                    label: "Platforms",
                    items: [
                        { label: "Web", slug: "get-started/web" },
                        { label: "Mobile", slug: "get-started/mobile" },
                        { label: "Mobile (experimental)", slug: "get-started/mobile-experimental" },
                        { label: ".NET MAUI", slug: "get-started/maui" },
                        { label: "Windows", slug: "get-started/windows" },
                        { label: "macOS", slug: "get-started/macos" },
                        { label: "Electron", slug: "get-started/electron" },
                    ],
                },
                {
                    label: "Frameworks",
                    items: [{ label: "Next.js", slug: "frameworks/nextjs" }],
                },
                {
                    label: "Testing frameworks",
                    items: [
                        { label: "Overview", slug: "testing-frameworks" },
                        { label: "NUnit", slug: "testing-frameworks/nunit" },
                        { label: "xUnit v3", slug: "testing-frameworks/xunit" },
                        { label: "TUnit", slug: "testing-frameworks/tunit" },
                    ],
                },
                {
                    label: "Features",
                    items: [
                        { label: "Authentication", slug: "features/signing-in" },
                        { label: "API testing", slug: "api-testing" },
                        { label: "Caching & self-healing", slug: "features/caching" },
                        { label: "Observation limits", slug: "features/agent-budgets" },
                        { label: "Test filters", slug: "docs/test-filters" },
                        { label: "Services", slug: "docs/services" },
                        { label: "Project tools", slug: "features/project-tools" },
                        { label: "Custom executors", slug: "features/custom-executors" },
                        { label: "Decision models", slug: "docs/decision-models" },
                        { label: "Explore and bug bash", slug: "docs/explore" },
                        { label: "Driving without a test runner", slug: "docs/core" },
                        { label: "e2e doctor", slug: "docs/doctor" },
                        { label: "Soft assertions & evidence", slug: "features/assertions" },
                        { label: "Debugging a run", slug: "features/debugging" },
                        { label: "Video & screenshots", slug: "features/video" },
                        { label: "Writing an engine", slug: "docs/writing-an-engine" },
                        { label: "Your coding agent", slug: "features/acp" },
                    ],
                },
                {
                    label: "Examples",
                    items: [
                        { label: "Overview", slug: "examples" },
                        { label: "Three languages", slug: "examples/i18n" },
                        { label: "File uploads", slug: "examples/file-upload" },
                        { label: "Location", slug: "examples/location" },
                        { label: "Face ID and fingerprint", slug: "examples/biometrics" },
                        { label: "Deep links", slug: "examples/deep-links" },
                        { label: "macOS Reminders", slug: "examples/macos-reminders" },
                    ],
                },
                {
                    label: "Migrate",
                    items: [
                        { label: "Overview", slug: "migrate" },
                        { label: "Playwright .NET", slug: "migrate/playwright" },
                        { label: "Cypress", slug: "migrate/cypress" },
                        { label: "Selenium .NET", slug: "migrate/selenium" },
                        { label: "Appium", slug: "migrate/appium" },
                        { label: "Detox", slug: "migrate/detox" },
                        { label: "Espresso", slug: "migrate/espresso" },
                        { label: "Maestro", slug: "migrate/maestro" },
                        { label: "TesterArmy", slug: "migrate/testerarmy" },
                    ],
                },
                {
                    label: "Integrations",
                    items: [
                        { label: "Overview", slug: "integrations" },
                        {
                            label: "Browsers and devices",
                            items: [
                                { label: "Argent Cloud", slug: "integrations/argent" },
                                { label: "Limrun", slug: "integrations/limrun" },
                                { label: "BrowserStack", slug: "integrations/browserstack" },
                                { label: "Revyl", slug: "integrations/revyl" },
                                { label: "TestMu AI", slug: "integrations/testmu" },
                            ],
                        },
                        {
                            label: "CI",
                            items: [
                                { label: "Pull request comments", slug: "integrations/github" },
                                { label: "GitLab CI/CD", slug: "integrations/gitlab" },
                                { label: "Vercel Previews", slug: "integrations/vercel-previews" },
                            ],
                        },
                        {
                            label: "Email",
                            items: [
                                { label: "AgentMail", slug: "integrations/agentmail" },
                                { label: "Humanless", slug: "integrations/humanless" },
                                { label: "Resend", slug: "integrations/resend" },
                                { label: "MailDev", slug: "integrations/maildev" },
                            ],
                        },
                        {
                            label: "API emulators",
                            items: [{ label: "emulate", slug: "integrations/emulate" }],
                        },
                    ],
                },                {
                    label: "Reference",
                    items: [
                        { label: "Environment variables", slug: "reference/environment" },
                        { label: "CLI", slug: "reference/cli" },
                        { label: "Runner", slug: "reference/runner" },
                        { label: "Config and app details", slug: "reference/config" },
                        { label: "Test behavior details", slug: "reference/test-behavior" },
                        { label: "Agent behavior details", slug: "reference/agent" },
                        { label: "Security rules", slug: "reference/security" },
                        { label: "Errors", slug: "reference/errors" },
                        { label: "Context and screens", slug: "reference/context" },
                        { label: "Launch and contexts", slug: "reference/core" },
                        { label: "Browser", slug: "reference/web" },
                        { label: "Mobile", slug: "reference/mobile" },
                        { label: "request", slug: "reference/request" },
                        { label: "Desktop", slug: "reference/desktop" },
                        { label: "Electron", slug: "reference/electron" },
                        { label: "MCP server", slug: "reference/mcp" },
                        { label: "Engine contract", slug: "reference/engine" },
                        {
                            label: "API",
                            collapsed: true,
                            items: apiSidebar,
                        },
                    ],
                },
                {
                    label: "Project",
                    items: [
                        { label: "Compatibility", slug: "compatibility" },
                        {
                            label: "Releases",
                            items: [
                                { label: "Overview", slug: "releases" },
                                { label: "v0.13.0", slug: "releases/v0-13-0" },
                                { label: "v0.12.0", slug: "releases/v0-12-0" },
                                { label: "v0.11.0", slug: "releases/v0-11-0" },
                                { label: "v0.10.0", slug: "releases/v0-10-0" },
                                { label: "v0.9.0", slug: "releases/v0-9-0" },
                                { label: "v0.8.0", slug: "releases/v0-8-0" },
                            ],
                        },
                        { label: "Contributing", slug: "contributing" },
                    ],
                },
            ],
        }),
    ],
});
