'use strict';
const fs=require('node:fs'),path=require('node:path');
const read=file=>fs.readFileSync(path.resolve(__dirname,file),'utf8');
const write=(file,data)=>fs.writeFileSync(path.resolve(__dirname,file),data,'utf8');
const image=file=>'data:image/png;base64,'+fs.readFileSync(path.resolve(__dirname,'../assets',file)).toString('base64');
const qrDir=path.dirname(require.resolve('qrcode-terminal/package.json'));
const source=path.join(qrDir,'vendor/QRCode');
const modules=fs.readdirSync(source).filter(f=>/^\w+\.js$/.test(f)).sort().map(f=>{
 const name='./'+path.basename(f,'.js');
 return JSON.stringify(name)+':function(module,require){\n'+read(path.join(source,f))+'\n}';
});
const encoder=[
 '/* QRCode for JavaScript by Kazuhiko Arase. Local CommonJS modules, bundled for a CSP-safe browser context.',
 read('QR-LICENSE.txt'),read(path.join(qrDir,'LICENSE')),'*/',
 'const QR=(()=>{const modules={',modules.join(',\n'),'};',
 'function require(name){const module={};modules[name](module,require);return module.exports}',
 'return require("./index")})();'
].join('\n');
const logo=image('tokin-header-logo.png'),scanner=image('tokin-scanner-photo.png');
const html=read('page.html').replace('/*STYLES*/',()=>read('styles.css')).replace('TOKEN_LOGO',logo).replaceAll('TOKEN_SCANNER',scanner);
write('index.html',html);
const js="(function(){'use strict';\n"+encoder+'\n'+read('app.js')+'\n})();\n';
write('bundle.js',js);
console.log('Built admin dashboard',Buffer.byteLength(html),'bytes HTML and',Buffer.byteLength(js),'bytes JavaScript');
