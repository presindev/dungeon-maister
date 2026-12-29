using Dm.Core.Story.Text;
using Xunit;

namespace Dm.Core.Tests.Director;

public class PersonTraitsTests
{
    [Theory]
    [InlineData("f", "town elder", "Small, straight-backed, seventy; a wolf-collared coat gone bald at the cuffs, and a pin polished by thumb.", "f,old,small,upright")]
    [InlineData("m", "pass warden", "Tall, stooped, frost-scarred ears; immaculate mittens.", "m,tall,stooped")]
    [InlineData("f", "hive-keeper", "Broad, sixtyish, veil pushed up over a felt cap.", "f,old,broad,hat")]
    [InlineData("m", "timber surveyor", "Round, neat, balding; a tray of mismatched buttons.", "m,round,bald")]
    [InlineData("f", "schoolgirl", "Gap-toothed, one plait undone, bee stings on two fingers.", "f,child,long_hair")]
    [InlineData("m", "lamp boy", "Soot moustache, enormous felt boots.", "m,child")]
    [InlineData("any", "", "A stout woman with grey braided hair and a green wool coat.", "f,broad,long_hair,hair_grey,coat_green")]
    [InlineData("any", "drover", "Una mujer alta, delgada, de pelo rojo y con un delantal.", "f,tall,lean,hair_red,apron")]
    [InlineData("m", "barquero", "Viejo, encorvado, con barba blanca y una capa azul.", "m,old,stooped,beard,hair_white,coat_blue")]
    [InlineData("f", "school matron", "Lean, forty-five, chapped nose; tomorrow's timetable inked on her wrist.", "f,lean")]
    // things are not people: none of these describe a body
    [InlineData("m", "smith", "An old coat, a broad smile, round spectacles, thin gloves and a child's mitten on a string.", "m")]
    [InlineData("m", "clerk", "Seventeen keys on a ring and a folding rule in his hatband.", "m")]
    public void A_description_becomes_a_body(string gender, string work, string look, string expected) =>
        Assert.Equal(expected, string.Join(",", PersonTraits.Of(gender, work, look)));

    [Theory]
    [InlineData("Seventeen, nine days in the post, and beginning to notice that he never chose it.", "m,young,lean")]
    [InlineData("Six years old, trims the refuge lamp, and commands an army of icicles.", "m,child,lean")]
    [InlineData("Setenta y dos años, y todavía sube al campanario.", "m,old,lean")]
    [InlineData("Diecisiete años, recién llegado.", "m,young,lean")]
    [InlineData("Dismissed after thirty years, he walked off with the only key.", "m,lean")]
    [InlineData("Seven sons and no patience.", "m,lean")]
    [InlineData("Nine winters at the gate.", "m,lean")]
    public void An_age_in_the_summary_counts_when_it_opens_it(string line, string expected) =>
        Assert.Equal(expected, string.Join(",", PersonTraits.Of("m", "gatekeeper", "Lanky, wind-burned.", line)));
}
