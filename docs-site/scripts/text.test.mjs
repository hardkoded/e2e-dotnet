import assert from "node:assert/strict";
import test from "node:test";
import { htmlBlocksToMarkdown, plainText } from "./text.mjs";

test("plainText keeps underscores in identifiers", () => {
    assert.equal(plainText("Reads `AWS_BEARER_TOKEN_BEDROCK` from the environment."), "Reads AWS_BEARER_TOKEN_BEDROCK from the environment.");
});

test("plainText unwraps escaped code and link tags", () => {
    assert.equal(plainText('or (&lt;code class="paramref"&gt;Closing&lt;/code&gt;) the end'), "or (Closing) the end");
});

test("plainText keeps angle brackets escaped", () => {
    assert.equal(plainText("Returns a Task&lt;T&gt; value."), "Returns a Task&lt;T&gt; value.");
});

test("htmlBlocksToMarkdown writes a table and a list as Markdown", () => {
    const html = '<table><thead><tr><th class="term">Failure</th><th>Code</th></tr></thead><tbody><tr><td>a | b</td><td>CANCELLED</td></tr></tbody></table><ul><li>One\n\nline.</li><li>Two.</li></ul>';
    assert.equal(htmlBlocksToMarkdown(html).replace(/\n{2,}/g, "\n\n").trim(), "| Failure | Code |\n| --- | --- |\n| a \\| b | CANCELLED |\n\n- One line.\n- Two.");
});

test("plainText drops tables and list markers", () => {
    assert.equal(plainText("Errors.\n\n| A | B |\n| --- | --- |\n\n- One.\n- Two."), "Errors. One. Two.");
});

test("htmlBlocksToMarkdown keeps every row of a table without a header", () => {
    assert.equal(htmlBlocksToMarkdown("<table><tbody><tr><td>A</td></tr></tbody></table>").trim(), "|  |\n| --- |\n| A |");
    assert.equal(htmlBlocksToMarkdown("<table></table>"), "");
});
