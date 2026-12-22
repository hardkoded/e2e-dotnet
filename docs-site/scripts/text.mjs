export function decode(value) {
    return String(value)
        .replace(/&#x([0-9a-f]+);/gi, (_, hex) => String.fromCodePoint(Number.parseInt(hex, 16)))
        .replace(/&#(\d+);/g, (_, dec) => String.fromCodePoint(Number(dec)))
        .replace(/&lt;/g, "<")
        .replace(/&gt;/g, ">")
        .replace(/&quot;/g, '"')
        .replace(/&apos;/g, "'")
        .replace(/&amp;/g, "&");
}

// Turns the HTML tables and lists that DocFX writes for <list> into Markdown. Raw tags would be escaped and shown as text.
export function htmlBlocksToMarkdown(text) {
    return text
        .replace(/<table>([\s\S]*?)<\/table>/g, (_, table) => {
            const rows = [...table.matchAll(/<tr>([\s\S]*?)<\/tr>/g)].map(([, row]) =>
                [...row.matchAll(/<t[hd](?:\s[^>]*)?>([\s\S]*?)<\/t[hd]>/g)].map(([, cell]) => oneLine(cell).replace(/\|/g, "\\|")),
            );
            const line = (cells) => `| ${cells.join(" | ")} |`;
            if (rows.length === 0) return "";
            // A list without a <listheader> has no header row, so its first item stays in the body.
            const [head, ...body] = table.includes("<thead>") ? rows : [rows[0].map(() => ""), ...rows];
            return `\n\n${[line(head), line(head.map(() => "---")), ...body.map(line)].join("\n")}\n\n`;
        })
        .replace(/<(ul|ol)>([\s\S]*?)<\/\1>/g, (_, tag, list) => {
            const items = [...list.matchAll(/<li>([\s\S]*?)<\/li>/g)].map(([, item], index) => `${tag === "ol" ? `${index + 1}.` : "-"} ${oneLine(item)}`);
            return `\n\n${items.join("\n")}\n\n`;
        });
}

function oneLine(value) {
    return value.replace(/\s+/g, " ").trim();
}

// Flattens rendered comment markdown to one line of MDX-safe text.
// Keeps underscores (AWS_BEARER_TOKEN_BEDROCK) and keeps &lt; and &gt; escaped, because the text lands in MDX bodies.
export function plainText(markdown) {
    return markdown
        // A summary is one line: a table is left to the type page, and a list keeps only its text.
        .replace(/^\|.*\|$/gm, "")
        .replace(/^(?:-|\d+\.) /gm, "")
        // The backticks go below, so a code span's angle brackets (Members<T>()) would reach MDX as a tag.
        .replace(/`([^`\n]*)`/g, (_, code) => code.replace(/</g, "&lt;").replace(/>/g, "&gt;"))
        .replace(/\[([^\]]+)\]\([^)]*\)/g, "$1")
        .replace(/<a\s+id="[^"]+"><\/a>/g, "")
        .replace(/&lt;(code|a)\b[^&]*?&gt;([\s\S]*?)&lt;\/\1&gt;/g, "$2")
        .replace(/[`*]/g, "")
        .replace(/\s+/g, " ")
        .trim();
}
