''' <summary>
''' Test that partial class modifiers are added to both parts
''' </summary>
Partial Class AClass
    Private anArrayWithNonStaticInitializerReferencingOtherPart(anInt) As Integer
    Protected Overridable ReadOnly Property BackingFieldSetInOtherPart As Integer
End Class
