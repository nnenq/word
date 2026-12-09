"""Собирает проект варианта: общие файлы из _shared + свои файлы, .csproj (.NET Framework 4.5) и .sln для Visual Studio."""
import os, sys, uuid, shutil
SHARED = os.path.dirname(os.path.abspath(__file__))

def write(path, text):
    # BOM + CRLF — чтобы старые Visual Studio и SSMS читали русский текст правильно
    with open(path, 'w', encoding='utf-8-sig', newline='\r\n') as f:
        f.write(text.replace('\r\n', '\n'))

def make(folder, ns, db, title, accent, forms, classes):
    proj = os.path.join(folder, ns)
    os.makedirs(proj, exist_ok=True)
    for name in ['Db.cs', 'ConnectForm.cs', 'Ui.cs', 'FieldForm.cs', 'Program.cs', 'TestsForm.cs', 'TestResult.cs']:
        t = open(os.path.join(SHARED, name), encoding='utf-8').read()
        t = t.replace('__NS__', ns).replace('__DB__', db).replace('__TITLE__', title).replace('__ACCENT__', accent)
        write(os.path.join(proj, name), t)
    # свои файлы проекта уже лежат в папке proj (пишутся отдельно) — тоже переводим в BOM + CRLF
    for name in forms + classes:
        p = os.path.join(proj, name)
        write(p, open(p, encoding='utf-8-sig').read())
    allforms = ['ConnectForm.cs', 'FieldForm.cs', 'TestsForm.cs'] + forms
    allclasses = ['Db.cs', 'Ui.cs', 'Program.cs', 'TestResult.cs'] + classes
    guid = '{' + str(uuid.uuid5(uuid.NAMESPACE_DNS, ns)).upper() + '}'
    compile_items = ''.join(f'    <Compile Include="{f}">\n      <SubType>Form</SubType>\n    </Compile>\n' for f in allforms)
    compile_items += ''.join(f'    <Compile Include="{c}" />\n' for c in allclasses)
    csproj = f'''<?xml version="1.0" encoding="utf-8"?>
<Project ToolsVersion="4.0" DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
    <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
    <ProjectGuid>{guid}</ProjectGuid>
    <OutputType>WinExe</OutputType>
    <RootNamespace>{ns}</RootNamespace>
    <AssemblyName>{ns}</AssemblyName>
    <TargetFrameworkVersion>v4.5</TargetFrameworkVersion>
    <FileAlignment>512</FileAlignment>
  </PropertyGroup>
  <PropertyGroup Condition=" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' ">
    <PlatformTarget>AnyCPU</PlatformTarget>
    <DebugSymbols>true</DebugSymbols>
    <DebugType>full</DebugType>
    <Optimize>false</Optimize>
    <OutputPath>bin\\Debug\\</OutputPath>
    <DefineConstants>DEBUG;TRACE</DefineConstants>
    <ErrorReport>prompt</ErrorReport>
    <WarningLevel>4</WarningLevel>
  </PropertyGroup>
  <PropertyGroup Condition=" '$(Configuration)|$(Platform)' == 'Release|AnyCPU' ">
    <PlatformTarget>AnyCPU</PlatformTarget>
    <DebugType>pdbonly</DebugType>
    <Optimize>true</Optimize>
    <OutputPath>bin\\Release\\</OutputPath>
    <DefineConstants>TRACE</DefineConstants>
    <ErrorReport>prompt</ErrorReport>
    <WarningLevel>4</WarningLevel>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="System" />
    <Reference Include="System.Core" />
    <Reference Include="System.Data" />
    <Reference Include="System.Drawing" />
    <Reference Include="System.Windows.Forms" />
    <Reference Include="System.Xml" />
    <Reference Include="System.Transactions" />
  </ItemGroup>
  <ItemGroup>
{compile_items}  </ItemGroup>
  <ItemGroup>
    <None Include="App.config" />
    <Content Include="..\\{db}.sql">
      <Link>{db}.sql</Link>
      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </Content>
  </ItemGroup>
  <Import Project="$(MSBuildToolsPath)\\Microsoft.CSharp.targets" />
</Project>
'''
    write(os.path.join(proj, ns + '.csproj'), csproj)
    write(os.path.join(proj, 'App.config'), '''<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup>
    <supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.5" />
  </startup>
</configuration>
''')
    sln = f'''
Microsoft Visual Studio Solution File, Format Version 12.00
# Visual Studio 2013
VisualStudioVersion = 12.0.21005.1
MinimumVisualStudioVersion = 10.0.40219.1
Project("{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}") = "{ns}", "{ns}\\{ns}.csproj", "{guid}"
EndProject
Global
	GlobalSection(SolutionConfigurationPlatforms) = preSolution
		Debug|Any CPU = Debug|Any CPU
		Release|Any CPU = Release|Any CPU
	EndGlobalSection
	GlobalSection(ProjectConfigurationPlatforms) = postSolution
		{guid}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
		{guid}.Debug|Any CPU.Build.0 = Debug|Any CPU
		{guid}.Release|Any CPU.ActiveCfg = Release|Any CPU
		{guid}.Release|Any CPU.Build.0 = Release|Any CPU
	EndGlobalSection
EndGlobal
'''
    write(os.path.join(folder, ns + '.sln'), sln)
