<?xml version="1.0" encoding="utf-8"?>
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="html" encoding="utf-8" doctype-system="about:legacy-compat" />
  <xsl:template match="/businessRules">
    <html lang="en">
      <head>
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <title>Business rules · Movie API</title>
        <style>
          * { box-sizing:border-box }
          body { margin:0; color:#152e3b; background:#f6f8f8; font:16px/1.55 system-ui,sans-serif }
          main { max-width:1100px; padding:36px 24px; margin:auto }
          header { border-bottom:2px solid #163640; padding-bottom:18px }
          h1,h2,p { margin:0 }
          h1 { font-size:clamp(2rem,4vw,3rem); letter-spacing:-.04em }
          h2 { font-size:1.55rem; line-height:1.3; margin:4px 0 10px }
          small,dt,h3 { color:#17665f; font-size:.78rem; font-weight:700; letter-spacing:.08em; text-transform:uppercase }
          .layout { display:grid; grid-template-columns:16rem minmax(0,1fr); gap:28px; padding-top:24px }
          nav { position:sticky; top:16px; align-self:start; max-height:96vh; overflow:auto }
          a { color:#155f65 }
          nav a { display:flex; gap:12px; align-items:baseline; color:inherit; font-size:.9rem; text-decoration:none; padding:10px 6px; border-bottom:1px solid #d5dfdf }
          nav a:hover,nav a:focus { background:#e2f1ef }
          code { font:600 .85rem ui-monospace,Consolas,monospace; color:#09665b }
          article { padding:clamp(16px,3vw,32px); scroll-margin-top:16px; border:1px solid #d6e0e0; border-radius:12px; margin-bottom:22px; background:white; overflow-wrap:anywhere }
          article:target { border-color:#15685f; box-shadow:inset 4px 0 #15685f }
          .summary { font-size:1.1rem; font-weight:500 }
          .review { margin-top:16px; padding:12px 16px; background:#f2f6f7; border-left:3px solid #6b828a }
          .review dt:first-child { margin-top:0 }
          .review dt { margin-top:12px }
          .pending { color:#713c08; background:#fff6e3; border-color:#d28a24 }
          .pending dt,.pending a { color:#844709 }
          .pending a { font-weight:600 }
          dt,h3 { margin:20px 0 4px }
          dd { margin:0 }
          .source { color:#48606d; font-size:.88rem }
          section { border-top:1px solid #d6e0e0; padding:12px 0 }
          .case { margin:10px 0; padding:2px 0 2px 14px; border-left:3px solid #d5e6e3; scroll-margin-top:20px }
          .case:target { background:#e2f1ef; border-color:#15685f }
          .case a { text-decoration:none }
          .case a:hover { text-decoration:underline }
          section p { font-size:.94rem }
          details { margin-top:5px; font-size:.87rem }
          summary { color:#00665b; cursor:pointer; font-weight:600 }
          ul { padding-left:20px; margin:6px 0 }
          li { margin-bottom:8px }
          .missing { color:#943700; font-weight:bold }
          footer { text-align:right; font-size:.9rem }
          @media(max-width:800px) { .layout { display:block } nav { position:static; margin-bottom:20px; max-height:none } main { padding:18px 12px } }
          @media print { nav,footer { display:none } .layout { display:block } article { break-before:page; border:none; padding:0 } article:first-child { break-before:auto } }
        </style>
      </head>
      <body>
        <main id="top">
          <header>
            <small>Movie API · Test plan</small>
            <h1>Business rules</h1>
            <p><xsl:value-of select="count(businessRule)" /> rules · <xsl:value-of select="count(businessRule/requiredTests/test)" /> scenarios. Expand a scenario to see its tagged methods. Test results are reported separately by xUnit.</p>
            <xsl:if test="businessRule[status='Needs clarification']">
              <p class="review pending">
                <strong>Needs clarification</strong>
                <xsl:for-each select="businessRule[status='Needs clarification']">
                  <xsl:text> · </xsl:text><a href="#{@id}"><xsl:value-of select="concat(@id, ' ', @title)" /></a>
                </xsl:for-each>
              </p>
            </xsl:if>
          </header>
          <div class="layout">
            <nav aria-label="Business rules">
              <xsl:for-each select="businessRule">
                <a href="#{@id}"><code><xsl:value-of select="@id" /></code><span><xsl:value-of select="@title" /></span></a>
              </xsl:for-each>
            </nav>
            <div><xsl:apply-templates select="businessRule" /></div>
          </div>
        </main>
      </body>
    </html>
  </xsl:template>
  <xsl:template match="businessRule">
    <article id="{@id}">
      <code><xsl:value-of select="@id" /></code>
      <h2><xsl:value-of select="@title" /></h2>
      <p class="summary"><xsl:value-of select="summary" /></p>
      <dl>
        <dt>Original requirement</dt>
        <dd><xsl:value-of select="original" /><div class="source"><xsl:value-of select="original/@reference" /></div></dd>
      </dl>
      <xsl:if test="status or assumption or edgeCase">
          <dl>
            <xsl:attribute name="class">review<xsl:if test="status='Needs clarification'"> pending</xsl:if></xsl:attribute>
            <xsl:if test="status">
              <dt>Clarification status</dt><dd><strong><xsl:value-of select="status" /></strong></dd>
            </xsl:if>
            <xsl:for-each select="assumption">
              <dt>Assumption</dt><dd><xsl:value-of select="." /></dd>
            </xsl:for-each>
            <xsl:for-each select="edgeCase">
              <dt>Edge case</dt>
              <dd>
                <xsl:value-of select="." />
                <xsl:if test="@testCase">
                  <br /><a href="#{@testCase}">See <xsl:value-of select="@testCase" /></a>
                </xsl:if>
              </dd>
            </xsl:for-each>
          </dl>
      </xsl:if>
      <dl>
        <dt>Current interpretation</dt><dd><xsl:value-of select="interpretation" /></dd>
        <dt>Enforcement rationale</dt>
        <dd>
          <xsl:value-of select="enforcementRationale" />
          <div class="source">Enforced by <xsl:value-of select="@enforcedBy" /> · <xsl:value-of select="@source" /></div>
        </dd>
        <dt>Enforcement scope</dt><dd><xsl:value-of select="enforcementScope" /></dd>
        <dt>Test strategy</dt><dd><xsl:value-of select="strategy" /></dd>
      </dl>
      <h3>Required test scenarios</h3>
      <xsl:for-each select="requiredTests">
        <section>
          <strong><xsl:value-of select="@type" /></strong>
          <xsl:apply-templates select="test" />
        </section>
      </xsl:for-each>
      <footer><a href="#top">Back to index</a></footer>
    </article>
  </xsl:template>
  <xsl:template match="requiredTests/test">
    <xsl:variable name="id" select="@id" />
    <xsl:variable name="type" select="../@type" />
    <xsl:variable name="methods" select="../../method[@caseId=$id and @type=$type]" />
    <div class="case" id="{@id}">
      <a href="#{@id}"><code><xsl:value-of select="@id" /></code></a>
      <p><xsl:value-of select="." /></p>
      <xsl:choose>
        <xsl:when test="$methods">
          <details>
            <summary>Tagged methods (<xsl:value-of select="count($methods)" />)</summary>
            <ul>
              <xsl:for-each select="$methods">
                <li><code><xsl:value-of select="." /></code>
                  <div class="source"><xsl:value-of select="@priority" /> · <xsl:value-of select="@file" /> · line <xsl:value-of select="@line" /></div>
                </li>
              </xsl:for-each>
            </ul>
          </details>
        </xsl:when>
        <xsl:otherwise><p class="missing">No matching test found for <xsl:value-of select="@id" /></p></xsl:otherwise>
      </xsl:choose>
    </div>
  </xsl:template>
</xsl:stylesheet>
