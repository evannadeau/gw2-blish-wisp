using System;
using System.Linq;
using System.Reflection;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class UsageTextTests
    {
        [Fact]
        public void TheQuestionFitsTheWindow() => Assert.All(UsageText.QuestionLines, l => Assert.InRange(l.Length, 1, WhatsNew.MaxLineLength));

        [Fact]
        public void TheWordsAreAsAgreed()
        {
            var texts = typeof(UsageText).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue())
                .Concat(UsageText.QuestionLines)
                .Concat(Enum.GetValues(typeof(UsageOutcome)).Cast<UsageOutcome>().Select(UsageText.DeleteResult))
                .Append(UsageText.WhatsSent(false, null, 0, null))
                .Append(UsageText.WhatsSent(true, UsageText.Example, 2, UsageText.Example));

            Assert.All(texts, t =>
            {
                Assert.DoesNotContain("anonymous", t, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain('\u2014', t);
                Assert.DoesNotContain('\u2013', t);
            });
        }

        [Fact]
        public void ADeleteSaysHowItWent()
        {
            Assert.Equal("Your usage stats have been removed from the server.", UsageText.DeleteResult(UsageOutcome.Deleted));

            var refused = UsageText.DeleteResult(UsageOutcome.Refused);
            Assert.Equal("The server couldn't delete it. What you shared is still there. Please try again later. If it keeps failing, tell me with the form below.", refused);

            // The line under the buttons has room for the longest text, so this one fits too.
            Assert.True(refused.Length < UsageText.DeleteNotSaved.Length);
        }

        [Fact]
        public void BeforeAYesItShowsAnExample()
        {
            var text = UsageText.WhatsSent(false, null, 0, null);
            Assert.Contains("NOTHING IS COUNTED OR SENT", text);
            Assert.Contains("made-up numbers", text);
        }
    }
}
