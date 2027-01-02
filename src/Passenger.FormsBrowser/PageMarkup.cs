namespace Passenger.FormsBrowser;

/// <summary>An element's markup and words as Internet Explorer writes them in its older ways (<see cref="PageWays"/>), by scripts the page runs: names in capitals, a line before each block, quotes only around what
/// needs them, and a paragraph's end no more than a line's.</summary>
internal static class PageMarkup
{
    private const string Blocks = "/^(address|blockquote|body|center|dd|dir|div|dl|dt|fieldset|form|h[1-6]|hr|li|menu|object|ol|p|table|tbody|tfoot|thead|td|th|tr|ul)$/i";

    /// <summary>What is in the element, or with it, as its tag.</summary>
    private const string Written = """
        function(e,whole){var out='',starts=true,
        blocks=BLOCKS,none=/^(area|base|br|col|embed|hr|img|input|link|meta|param)$/i,
        bare=/^(checked|compact|defer|disabled|ismap|multiple|noresize|noshade|nowrap|readonly|selected)$/i,
        known=/^(accesskey|action|align|alt|background|bgcolor|border|cellpadding|cellspacing|class|color|cols|colspan|content|dir|enctype|face|for|height|http-equiv|id|lang|language|maxlength|media|method|name|on\w+|rel|rows|rowspan|scope|size|span|start|tabindex|target|title|type|usemap|valign|value|width)$/i,
        cased={checked:'CHECKED',readonly:'readOnly',nowrap:'noWrap',ismap:'isMap',noshade:'noShade',noresize:'noResize'},
        order=['lang','id','title','class','style','dir','disabled','checked','readonly','selected','alt','type','href','src','value','name'],
        style=STYLE;
        function place(a){var i=order.indexOf(a.name);return i<0?order.length:i;}
        function text(t){return t.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/\u00a0/g,'&nbsp;');}
        function attribute(n,a){var name=a.name,value=a.value;
        if(bare.test(name))return ' '+(cased[name]||name);
        if(name==='type'&&n.tagName==='INPUT'&&/^text$/i.test(value))return '';
        if(name==='style')return style(n)?' style="'+style(n).replace(/"/g,"'")+'"':'';
        if((name==='href'||name==='src')&&n.tagName!=='AREA')value=n[name]||value;
        value=value.replace(/&/g,'&amp;');
        if(known.test(name)&&/^[^\s"'<>=]+$/.test(value))return ' '+name+'='+value;
        return ' '+name+'='+(value.indexOf('"')<0?'"'+value+'"':"'"+value+"'");}
        function put(t){out+=t;}
        function within(n,pre){n.childNodes.forEach(function(c){one(c,pre);});}
        function one(n,pre){if(n.nodeType===3){var t=n.data;if(!pre){t=t.replace(/[ \t\r\n\f]+/g,' ');if(starts)t=t.replace(/^ /,'');}if(t){put(pre==='raw'?t:text(t));starts=!pre&&/ $/.test(t);}return;}
        if(n.nodeType===8){put('<!--'+n.data+'-->');return;}
        if(n.nodeType!==1)return;
        var name=n.tagName,block=blocks.test(name);
        if(block&&(out||n===e))put('\r\n');
        tag(n);
        if(!none.test(name)){if(block)starts=true;
        within(n,/^(script|style)$/i.test(name)?'raw':pre||/^(pre|textarea)$/i.test(name));put('</'+name+'>');}
        starts=block||!none.test(name)&&starts;}
        function tag(n){put('<'+n.tagName+Array.prototype.slice.call(n.attributes).map(function(a,i){return {a:a,i:i,p:place(a)};}).sort(function(a,b){return a.p-b.p||a.i-b.i;}).map(function(x){return attribute(n,x.a);}).join('')+'>');}
        if(whole){var block=blocks.test(e.tagName),inner;tag(e);var head=out;out='';if(!none.test(e.tagName)){within(e,/^(pre|textarea)$/i.test(e.tagName));out+='</'+e.tagName+'>';}
        return ((block?'\r\n':'')+head+out).replace(/\r?\n/g,'\r\n');}
        within(e,/^(script|style)$/i.test(e.tagName)?'raw':/^(pre|textarea)$/i.test(e.tagName));return out.replace(/\r?\n/g,'\r\n');}
        """;

    /// <summary>What its tag says of how it is drawn: each name in capitals that is one, and those that are none as they were written, which a page of today keeps in the tag alone.</summary>
    private const string Drawn = """
        function(n){return (n.getAttribute('style')||'').split(/;(?![^(]*\))/).map(function(one){var i=one.indexOf(':');if(i<1)return '';var name=one.slice(0,i).trim(),value=one.slice(i+1).trim();
        return value&&(CSS.supports(name,'inherit')?name.toUpperCase():name)+': '+value;}).filter(Boolean).join('; ');}
        """;

    /// <summary>What a person reads in it, each block on a line of its own.</summary>
    private const string Read = """
        function(e){var out='',due=false,starts=true,blocks=BLOCKS;
        function line(){if(out&&!/\n$/.test(out))due=true;starts=true;}
        function put(t){if(due){out+='\n';due=false;}out+=t;}
        function one(n,pre){if(n.nodeType===3){var t=n.data;if(!pre){t=t.replace(/[ \t\r\n\f]+/g,' ');if(starts)t=t.replace(/^ /,'');}if(t){put(t);starts=!pre&&/ $/.test(t);}return;}
        if(n.nodeType!==1||/^(head|noscript|script|style)$/i.test(n.tagName)||getComputedStyle(n).display==='none'&&n.isConnected)return;
        if(n.tagName==='BR'){put('\n');starts=true;return;}
        var block=blocks.test(n.tagName)&&!/^t[dh]$/i.test(n.tagName);
        if(block)line();
        if(n.tagName==='TEXTAREA')put(n.value);else n.childNodes.forEach(function(c){one(c,pre||n.tagName==='PRE');});
        if(block)line();}
        e.childNodes.forEach(function(c){one(c,e.tagName==='PRE');});return out;}
        """;

    /// <summary>What is in an element, in the ways its page is read back in.</summary>
    public static string Inner(string element, string areOld) => Either(element, areOld, $"({Of(Written)})(e,false)", "e.innerHTML");

    public static string Outer(string element, string areOld) => Either(element, areOld, $"({Of(Written)})(e,true)", "e.outerHTML");

    public static string Words(string element, string areOld) => Either(element, areOld, $"({Of(Read)})(e)", "e.innerText");

    public static string Style(string element, string areOld) => Either(element, areOld, $"({Drawn})(e)", "e.style.cssText");

    private static string Of(string script) => script.Replace("BLOCKS", Blocks, StringComparison.Ordinal).Replace("STYLE", Drawn, StringComparison.Ordinal);

    private static string Either(string element, string areOld, string old, string later) => $"(function(e){{return {areOld}?{old}:{later};}})({element})";
}
